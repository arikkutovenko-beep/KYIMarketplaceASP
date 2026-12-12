namespace KYIMarketplace.Controllers.V1;

[Route("api/v1/products")]
public class ProductsController : ApiControllerBase
{
    private static readonly TimeSpan ListTtl = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan HomeTtl = TimeSpan.FromMinutes(10);

    private readonly IApplicationDbContext _db;
    private readonly ICacheService _cache;

    public ProductsController(IApplicationDbContext db, ICacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    // ---------- Список: пошук + фільтри + сортування + пагінація ----------

    [HttpGet]
    public async Task<ActionResult<PaginatedList<ProductListItemDto>>> List([FromQuery] ProductListQuery f, CancellationToken ct)
    {
        var (page, size) = Paging(f.Page, f.PageSize, 60);

        var key = await ProductCache.KeyAsync(_cache, "list", $"{TokenHasher.Sha256(CacheKeyOf(f))[..32]}:{page}:{size}", ct);
        var cached = await _cache.GetAsync<CachedProductPage>(key, ct);
        if (cached != null) return new PaginatedList<ProductListItemDto>(cached.Items, cached.Total, page, size);

        var q = await ApplyScopeAsync(_db.Products.AsNoTracking(), f, ct);
        q = ApplyFacets(q, f);
        q = ApplySort(q, f);

        var result = await PaginatedList<ProductListItemDto>.CreateAsync(q.Select(ProductProjections.ListItem), page, size, ct);
        await _cache.SetAsync(key, new CachedProductPage(result.Items.ToList(), result.TotalCount), ListTtl, ct);
        return result;
    }

    /// <summary>Автодоповнення пошуку: товари + категорії.</summary>
    [HttpGet("suggest")]
    public async Task<ActionResult<SuggestResponse>> Suggest([FromQuery] string? q, CancellationToken ct)
    {
        var text = (q ?? string.Empty).Trim();
        if (text.Length < 2) return new SuggestResponse(new(), new());

        var key = await ProductCache.KeyAsync(_cache, "suggest", TokenHasher.Sha256(text.ToLowerInvariant())[..32], ct);
        var cached = await _cache.GetAsync<SuggestResponse>(key, ct);
        if (cached != null) return cached;

        var pattern = $"%{SearchHelper.EscapeLike(text)}%";
        var products = await _db.Products.AsNoTracking()
            .Where(p => p.IsActive && p.Seller.Status == SellerStatus.Approved && (EF.Functions.ILike(p.NameUk, pattern) || EF.Functions.ILike(p.NameEn, pattern)
                        || p.Variants.Any(v => EF.Functions.ILike(v.Sku, pattern))))
            .OrderByDescending(p => p.SalesCount)
            .Take(6)
            .Select(p => new SuggestProductDto(
                p.Id, p.Slug, p.NameUk, p.NameEn,
                p.Variants.SelectMany(v => v.Images).OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(),
                p.Variants.OrderBy(v => v.Price).Select(v => v.Price).FirstOrDefault()))
            .ToListAsync(ct);

        var all = await CategoryTreeHelper.GetAllAsync(_db, _cache, ct);
        var categories = all
            .Where(c => c.NameUk.Contains(text, StringComparison.OrdinalIgnoreCase) || c.NameEn.Contains(text, StringComparison.OrdinalIgnoreCase))
            .Take(4)
            .Select(c => new BreadcrumbDto(c.Id, c.NameUk, c.NameEn, c.Slug))
            .ToList();

        var response = new SuggestResponse(products, categories);
        await _cache.SetAsync(key, response, TimeSpan.FromMinutes(5), ct);
        return response;
    }

    /// <summary>Значення фільтрів для поточної вибірки (бренди, продавці, діапазон цін, характеристики).</summary>
    [HttpGet("filters")]
    public async Task<ActionResult<ProductFiltersDto>> Filters([FromQuery] ProductListQuery f, CancellationToken ct)
    {
        var key = await ProductCache.KeyAsync(_cache, "filters", TokenHasher.Sha256($"{f.Q?.Trim().ToLowerInvariant()}|{f.CategoryId}|{f.CategorySlug}")[..32], ct);
        var cached = await _cache.GetAsync<ProductFiltersDto>(key, ct);
        if (cached != null) return cached;

        var baseQ = await ApplyScopeAsync(_db.Products.AsNoTracking(), f, ct);

        var brands = (await baseQ.GroupBy(p => new { p.BrandId, p.Brand.Name })
                .Select(g => new { g.Key.BrandId, g.Key.Name, Count = g.Count() }).ToListAsync(ct))
            .OrderBy(x => x.Name).Select(x => new FacetDto(x.BrandId, x.Name, x.Count)).ToList();

        var sellers = (await baseQ.GroupBy(p => new { p.SellerId, p.Seller.Name })
                .Select(g => new { g.Key.SellerId, g.Key.Name, Count = g.Count() }).ToListAsync(ct))
            .OrderBy(x => x.Name).Select(x => new FacetDto(x.SellerId, x.Name, x.Count)).ToList();

        var prices = baseQ.SelectMany(p => p.Variants);
        var min = await prices.MinAsync(v => (decimal?)v.Price, ct);
        var max = await prices.MaxAsync(v => (decimal?)v.Price, ct);

        var attributes = new List<AttributeFacetDto>();
        var categoryId = await ResolveCategoryIdAsync(f, ct);
        if (categoryId != null)
        {
            var all = await CategoryTreeHelper.GetAllAsync(_db, _cache, ct);
            var chainIds = CategoryTreeHelper.Chain(all, categoryId.Value).Select(c => c.Id).ToList();

            var defs = await _db.AttributeDefinitions.AsNoTracking()
                .Where(d => chainIds.Contains(d.CategoryId) && d.IsFilterable).ToListAsync(ct);
            var defIds = defs.Select(d => d.Id).ToList();

            if (defIds.Count > 0)
            {
                var productIds = baseQ.Select(p => p.Id);
                var values = await _db.ProductAttributeValues.AsNoTracking()
                    .Where(a => defIds.Contains(a.AttributeDefinitionId) && productIds.Contains(a.ProductId))
                    .GroupBy(a => new { a.AttributeDefinitionId, a.ValueUk, a.ValueEn })
                    .Select(g => new { g.Key.AttributeDefinitionId, g.Key.ValueUk, g.Key.ValueEn, Count = g.Count() })
                    .ToListAsync(ct);

                foreach (var def in defs.OrderBy(x => x.NameUk))
                {
                    var vals = values.Where(v => v.AttributeDefinitionId == def.Id)
                        .OrderBy(v => v.ValueUk)
                        .Select(v => new AttributeValueFacetDto(v.ValueUk, v.ValueEn, v.Count)).ToList();
                    if (vals.Count > 0)
                        attributes.Add(new AttributeFacetDto(def.Id, def.NameUk, def.NameEn, def.UnitUk, def.UnitEn, vals));
                }
            }
        }

        // Фасет "Категорія" з кількістю (для пошуку по всьому каталогу або всередині батьківської категорії)
        var categories = (await baseQ.GroupBy(p => new { p.CategoryId, p.Category.Slug, p.Category.NameUk, p.Category.NameEn })
                .Select(g => new { g.Key.CategoryId, g.Key.Slug, g.Key.NameUk, g.Key.NameEn, Count = g.Count() }).ToListAsync(ct))
            .OrderByDescending(x => x.Count).ThenBy(x => x.NameUk)
            .Select(x => new CategoryFacetDto(x.CategoryId, x.Slug, x.NameUk, x.NameEn, x.Count)).ToList();

        // Фасет "Рейтинг": скільки товарів має N★ і вище
        var ratingRows = await baseQ.Where(p => p.ReviewsCount > 0).Select(p => p.AverageRating).ToListAsync(ct);
        var ratings = new[] { 4, 3, 2, 1 }.Select(n => new RatingFacetDto(n, ratingRows.Count(r => r >= n))).ToList();

        var total = await baseQ.CountAsync(ct);

        var result = new ProductFiltersDto(min, max, brands, sellers, attributes, categories, ratings, total);
        await _cache.SetAsync(key, result, TimeSpan.FromMinutes(5), ct);
        return result;
    }

    // ---------- Головна сторінка: хіти, новинки, акції ----------

    [HttpGet("bestsellers")]
    public Task<ActionResult<List<ProductListItemDto>>> Bestsellers([FromQuery] int take = 12, CancellationToken ct = default) =>
        HomeListAsync("bestsellers", take, q => q.OrderByDescending(p => p.SalesCount).ThenBy(p => p.Id), ct);

    [HttpGet("new")]
    public Task<ActionResult<List<ProductListItemDto>>> New([FromQuery] int take = 12, CancellationToken ct = default) =>
        HomeListAsync("new", take, q => q.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id), ct);

    [HttpGet("sale")]
    public Task<ActionResult<List<ProductListItemDto>>> Sale([FromQuery] int take = 12, CancellationToken ct = default) =>
        HomeListAsync("sale", take,
            q => q.Where(p => p.Variants.Any(v => v.OldPrice != null && v.OldPrice > v.Price && v.StockQuantity > 0))
                  .OrderByDescending(p => p.SalesCount).ThenBy(p => p.Id), ct);

    private async Task<ActionResult<List<ProductListItemDto>>> HomeListAsync(
        string area, int take, Func<IQueryable<Product>, IOrderedQueryable<Product>> shape, CancellationToken ct)
    {
        take = Math.Clamp(take, 1, 30);
        var key = await ProductCache.KeyAsync(_cache, "home", $"{area}:{take}", ct);
        var cached = await _cache.GetAsync<List<ProductListItemDto>>(key, ct);
        if (cached != null) return cached;

        var list = await shape(_db.Products.AsNoTracking().Where(p => p.IsActive && p.Seller.Status == SellerStatus.Approved))
            .Take(take).Select(ProductProjections.ListItem).ToListAsync(ct);
        await _cache.SetAsync(key, list, HomeTtl, ct);
        return list;
    }

    // ---------- Картка товару ----------

    [HttpGet("{idOrSlug}")]
    public async Task<ActionResult<ProductDetailsDto>> Get(string idOrSlug, CancellationToken ct)
    {
        var query = _db.Products.AsNoTracking().AsSplitQuery()
            .Include(p => p.Brand)
            .Include(p => p.Seller)
            .Include(p => p.Variants).ThenInclude(v => v.Images)
            .Include(p => p.AttributeValues).ThenInclude(a => a.AttributeDefinition)
            .Where(p => p.IsActive && p.Seller.Status == SellerStatus.Approved);

        query = Guid.TryParse(idOrSlug, out var id) ? query.Where(p => p.Id == id) : query.Where(p => p.Slug == idOrSlug);
        var product = await query.FirstOrDefaultAsync(ct);
        if (product == null) return Fail(404, "Товар не знайдено.");

        var all = await CategoryTreeHelper.GetAllAsync(_db, _cache, ct);
        var questionsCount = await _db.ProductQuestions.CountAsync(x => x.ProductId == product.Id && x.Status == ModerationStatus.Approved, ct);

        return new ProductDetailsDto(
            product.Id, product.Slug, product.NameUk, product.NameEn, product.DescriptionUk, product.DescriptionEn,
            product.AverageRating, product.ReviewsCount, product.SalesCount,
            new BrandDto(product.Brand.Id, product.Brand.Name, product.Brand.Slug, product.Brand.LogoUrl),
            SellerMapper.ToInfo(product.Seller),
            CategoryTreeHelper.Breadcrumbs(all, product.CategoryId),
            product.Variants.OrderByDescending(v => v.IsDefault).ThenBy(v => v.Price)
                .Select(v => new VariantDto(v.Id, v.Sku, v.VariantNameUk, v.VariantNameEn, v.Price, v.OldPrice, v.StockQuantity, v.IsDefault,
                    v.Images.OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder)
                        .Select(i => new ImageDto(i.Id, i.Url, i.IsMain, i.SortOrder)).ToList()))
                .ToList(),
            product.AttributeValues.OrderBy(a => a.AttributeDefinition.NameUk)
                .Select(a => new ProductAttributeDto(a.AttributeDefinitionId, a.AttributeDefinition.NameUk, a.AttributeDefinition.NameEn,
                    a.AttributeDefinition.UnitUk, a.AttributeDefinition.UnitEn, a.ValueUk, a.ValueEn))
                .ToList(),
            questionsCount);
    }

    [HttpGet("{id:guid}/related")]
    public async Task<ActionResult<List<ProductListItemDto>>> Related(Guid id, [FromQuery] int take = 8, CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, 20);
        var categoryId = await _db.Products.Where(p => p.Id == id).Select(p => (Guid?)p.CategoryId).FirstOrDefaultAsync(ct);
        if (categoryId == null) return Fail(404, "Товар не знайдено.");

        return await _db.Products.AsNoTracking()
            .Where(p => p.IsActive && p.Seller.Status == SellerStatus.Approved && p.CategoryId == categoryId && p.Id != id)
            .OrderByDescending(p => p.SalesCount)
            .Take(take)
            .Select(ProductProjections.ListItem)
            .ToListAsync(ct);
    }

    // ---------- Побудова запиту ----------

    private async Task<Guid?> ResolveCategoryIdAsync(ProductListQuery f, CancellationToken ct)
    {
        if (f.CategoryId == null && string.IsNullOrWhiteSpace(f.CategorySlug)) return null;
        var all = await CategoryTreeHelper.GetAllAsync(_db, _cache, ct);
        return (f.CategoryId != null
            ? all.FirstOrDefault(c => c.Id == f.CategoryId)
            : all.FirstOrDefault(c => c.Slug == f.CategorySlug))?.Id;
    }

    /// <summary>Активні товари + категорія (з підкатегоріями) + текстовий пошук.</summary>
    private async Task<IQueryable<Product>> ApplyScopeAsync(IQueryable<Product> q, ProductListQuery f, CancellationToken ct)
    {
        q = q.Where(p => p.IsActive && p.Seller.Status == SellerStatus.Approved);

        if (f.CategoryId != null || !string.IsNullOrWhiteSpace(f.CategorySlug))
        {
            var rootId = await ResolveCategoryIdAsync(f, ct);
            if (rootId == null) return q.Where(p => false);

            var all = await CategoryTreeHelper.GetAllAsync(_db, _cache, ct);
            var ids = CategoryTreeHelper.DescendantIds(all, rootId.Value);
            q = q.Where(p => ids.Contains(p.CategoryId));
        }

        // Пошук: кожне слово має зустрітися в назві/бренді/категорії/опису/артикулі
        foreach (var term in SearchHelper.Tokenize(f.Q))
        {
            var pattern = $"%{SearchHelper.EscapeLike(term)}%";
            q = q.Where(p =>
                EF.Functions.ILike(p.NameUk, pattern) || EF.Functions.ILike(p.NameEn, pattern) ||
                EF.Functions.ILike(p.Brand.Name, pattern) ||
                EF.Functions.ILike(p.Category.NameUk, pattern) || EF.Functions.ILike(p.Category.NameEn, pattern) ||
                EF.Functions.ILike(p.DescriptionUk, pattern) || EF.Functions.ILike(p.DescriptionEn, pattern) ||
                p.Variants.Any(v => EF.Functions.ILike(v.Sku, pattern)));
        }

        return q;
    }

    /// <summary>Фільтри: бренд, продавець, ціна, наявність, акція, характеристики.</summary>
    private static IQueryable<Product> ApplyFacets(IQueryable<Product> q, ProductListQuery f)
    {
        if (f.BrandIds is { Count: > 0 })
        {
            var brandIds = f.BrandIds;
            q = q.Where(p => brandIds.Contains(p.BrandId));
        }

        if (f.SellerIds is { Count: > 0 })
        {
            var sellerIds = f.SellerIds;
            q = q.Where(p => sellerIds.Contains(p.SellerId));
        }

        if (f.MinPrice != null && f.MaxPrice != null)
        {
            var min = f.MinPrice.Value;
            var max = f.MaxPrice.Value;
            q = q.Where(p => p.Variants.Any(v => v.Price >= min && v.Price <= max));
        }
        else if (f.MinPrice != null)
        {
            var min = f.MinPrice.Value;
            q = q.Where(p => p.Variants.Any(v => v.Price >= min));
        }
        else if (f.MaxPrice != null)
        {
            var max = f.MaxPrice.Value;
            q = q.Where(p => p.Variants.Any(v => v.Price <= max));
        }

        if (f.MinRating is > 0)
        {
            var minRating = Math.Min(f.MinRating.Value, 5);
            q = q.Where(p => p.ReviewsCount > 0 && p.AverageRating >= minRating);
        }

        if (f.InStock == true) q = q.Where(p => p.Variants.Any(v => v.StockQuantity > 0));
        if (f.OnSale == true) q = q.Where(p => p.Variants.Any(v => v.OldPrice != null && v.OldPrice > v.Price));

        if (f.Attr is { Count: > 0 })
        {
            var groups = f.Attr
                .Select(a => a.Split(':', 2))
                .Where(parts => parts.Length == 2 && Guid.TryParse(parts[0], out _) && !string.IsNullOrWhiteSpace(parts[1]))
                .GroupBy(parts => Guid.Parse(parts[0]), parts => parts[1].Trim());

            foreach (var g in groups)
            {
                var defId = g.Key;
                var values = g.ToList();
                q = q.Where(p => p.AttributeValues.Any(a =>
                    a.AttributeDefinitionId == defId && (values.Contains(a.ValueUk) || values.Contains(a.ValueEn))));
            }
        }

        return q;
    }

    private static IQueryable<Product> ApplySort(IQueryable<Product> q, ProductListQuery f) => f.Sort switch
    {
        "price_asc" => q.OrderBy(p => p.Variants.Min(v => (decimal?)v.Price)).ThenBy(p => p.Id),
        "price_desc" => q.OrderByDescending(p => p.Variants.Min(v => (decimal?)v.Price)).ThenBy(p => p.Id),
        "newest" => q.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id),
        "rating" => q.OrderByDescending(p => p.AverageRating).ThenByDescending(p => p.ReviewsCount).ThenBy(p => p.Id),
        _ => q.OrderByDescending(p => p.SalesCount).ThenBy(p => p.Id)
    };

    private static string CacheKeyOf(ProductListQuery f) => string.Join("|",
        f.Q?.Trim().ToLowerInvariant(), f.CategoryId, f.CategorySlug,
        string.Join(",", (f.BrandIds ?? new()).Order()), string.Join(",", (f.SellerIds ?? new()).Order()),
        f.MinPrice, f.MaxPrice, f.InStock, f.OnSale, f.MinRating,
        string.Join(",", (f.Attr ?? new()).Order()), f.Sort);
}
