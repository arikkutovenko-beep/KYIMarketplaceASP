namespace KYIMarketplace.Controllers.V1;

[Route("api/v1/products")]
public class ProductsController : ApiControllerBase
{
    private const int MaxCompare = 4;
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
        q = await ApplyCategoryFacetAsync(q, f, ct);
        if (f.FreeDelivery == true) q = await ApplyFreeDeliveryAsync(q, ct);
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
        var key = await ProductCache.KeyAsync(_cache, "filters", TokenHasher.Sha256($"{f.Q?.Trim().ToLowerInvariant()}|{f.CategoryId}|{f.CategorySlug}|{string.Join(",", (f.CategoryIds ?? new()).Order())}|{f.OnSale}")[..32], ct);
        var cached = await _cache.GetAsync<ProductFiltersDto>(key, ct);
        if (cached != null) return cached;

        var baseQ = await ApplyScopeAsync(_db.Products.AsNoTracking(), f, ct);
        // сторінка "Знижки": кількість у фільтрах має рахуватися лише серед акційних товарів
        if (f.OnSale == true) baseQ = baseQ.Where(p => p.Variants.Any(v => v.OldPrice != null && v.OldPrice > v.Price));

        var brands = (await baseQ.GroupBy(p => new { p.BrandId, p.Brand.Name, p.Brand.Slug })
                .Select(g => new { g.Key.BrandId, g.Key.Name, g.Key.Slug, Count = g.Count() }).ToListAsync(ct))
            .OrderBy(x => x.Name).Select(x => new FacetDto(x.BrandId, x.Name, x.Count, x.Slug)).ToList();

        var sellers = (await baseQ.GroupBy(p => new { p.SellerId, p.Seller.Name })
                .Select(g => new { g.Key.SellerId, g.Key.Name, Count = g.Count() }).ToListAsync(ct))
            .OrderBy(x => x.Name).Select(x => new FacetDto(x.SellerId, x.Name, x.Count)).ToList();

        var prices = await baseQ.SelectMany(p => p.Variants).Select(v => v.Price).ToListAsync(ct);
        decimal? min = prices.Count == 0 ? null : prices.Min();
        decimal? max = prices.Count == 0 ? null : prices.Max();

        var attributes = new List<AttributeFacetDto>();
        var all = await CategoryTreeHelper.GetAllAsync(_db, _cache, ct);

        // Характеристики беремо від вибраних категорій; у пошуку без категорії - від категорій знайдених товарів
        var attributeScope = new List<Guid>();
        if (f.CategoryIds is { Count: > 0 }) attributeScope.AddRange(f.CategoryIds);
        else if (await ResolveCategoryIdAsync(f, ct) is { } categoryId) attributeScope.Add(categoryId);
        else if (!string.IsNullOrWhiteSpace(f.Q)) attributeScope.AddRange(await baseQ.Select(p => p.CategoryId).Distinct().ToListAsync(ct));

        if (attributeScope.Count > 0)
        {
            var chainIds = attributeScope.SelectMany(id => CategoryTreeHelper.Chain(all, id)).Select(c => c.Id).Distinct().ToList();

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
                        .Select(v => new AttributeValueFacetDto(v.ValueUk, v.ValueEn, v.Count, def.IsColor ? ColorPalette.HexOf(v.ValueEn) : null)).ToList();
                    if (vals.Count > 0)
                        attributes.Add(new AttributeFacetDto(def.Id, def.NameUk, def.NameEn, def.UnitUk, def.UnitEn, vals, def.IsColor));
                }
            }
        }

        // Фасет "Категорія" з кількістю (для пошуку по всьому каталогу або всередині батьківської категорії)
        var categories = (await baseQ.GroupBy(p => new { p.CategoryId, p.Category.Slug, p.Category.NameUk, p.Category.NameEn })
                .Select(g => new { g.Key.CategoryId, g.Key.Slug, g.Key.NameUk, g.Key.NameEn, Count = g.Count() }).ToListAsync(ct))
            .OrderByDescending(x => x.Count).ThenBy(x => x.NameUk)
            .Select(x => new CategoryFacetDto(x.CategoryId, x.Slug, x.NameUk, x.NameEn, x.Count)).ToList();

        // Фасет "Колір": характеристика своя в кожному розділі, тож об'єднуємо за назвою кольору
        var scopeIds = baseQ.Select(p => p.Id);
        var colors = (await _db.ProductAttributeValues.AsNoTracking()
                .Where(a => a.AttributeDefinition.IsColor && scopeIds.Contains(a.ProductId))
                .GroupBy(a => new { a.ValueUk, a.ValueEn })
                .Select(g => new { g.Key.ValueUk, g.Key.ValueEn, Count = g.Count() }).ToListAsync(ct))
            .OrderByDescending(x => x.Count).ThenBy(x => x.ValueUk)
            .Select(x => new AttributeValueFacetDto(x.ValueUk, x.ValueEn, x.Count, ColorPalette.HexOf(x.ValueEn))).ToList();

        // Фасет "Рейтинг": скільки товарів має N★ і вище
        var ratingRows = await baseQ.Where(p => p.ReviewsCount > 0).Select(p => p.AverageRating).ToListAsync(ct);
        var ratings = new[] { 4, 3, 2, 1 }.Select(n => new RatingFacetDto(n, ratingRows.Count(r => r >= n))).ToList();

        var total = await baseQ.CountAsync(ct);

        var result = new ProductFiltersDto(min, max, brands, sellers, attributes, categories, ratings, total, PriceHistogram.Build(prices), colors);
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

    /// <summary>
    /// "Рекомендації для вас". Авторизованому - за його переглядами, списком бажань і покупками;
    /// гостю - за ids переглянутих товарів (фронтенд зберігає їх у браузері); без історії - хіти продажів.
    /// </summary>
    [HttpGet("recommended")]
    public async Task<ActionResult<List<ProductListItemDto>>> Recommended([FromQuery] List<Guid>? ids, [FromQuery] int take = 10, CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, 30);
        var interested = (ids ?? new List<Guid>()).Take(20).ToList();
        var purchased = new List<Guid>();
        if (CurrentUserId is { } uid)
        {
            var signals = await Recommendations.SignalsAsync(_db, uid, ct);
            interested = signals.Interested.Concat(interested).Distinct().ToList();
            purchased = signals.Purchased;
        }

        var source = interested.Concat(purchased).Distinct().ToList();
        var categoryIds = source.Count == 0
            ? new List<Guid>()
            : await _db.Products.AsNoTracking().Where(p => source.Contains(p.Id)).Select(p => p.CategoryId).Distinct().ToListAsync(ct);

        return await Recommendations.BuildAsync(_db, categoryIds, source, take, ct);
    }

    /// <summary>Картки за списком id (порядок зберігається): "Нещодавно переглянуті" та обране гостя.</summary>
    [HttpGet("batch")]
    public async Task<ActionResult<List<ProductListItemDto>>> Batch([FromQuery] List<Guid>? ids, CancellationToken ct) =>
        await ProductProjections.ByIdsAsync(_db, (ids ?? new List<Guid>()).Distinct().Take(50).ToList(), ct);

    // ---------- Пошук: пов'язані запити та порівняння ----------

    /// <summary>Підказки "Related" під заголовком пошуку: категорії та бренди знайдених товарів.</summary>
    [HttpGet("related-searches")]
    public async Task<ActionResult<List<RelatedSearchDto>>> RelatedSearches([FromQuery] string? q, [FromQuery] int take = 5, CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, 10);
        var text = (q ?? string.Empty).Trim();

        var key = await ProductCache.KeyAsync(_cache, "related", $"{TokenHasher.Sha256(text.ToLowerInvariant())[..32]}:{take}", ct);
        var cached = await _cache.GetAsync<List<RelatedSearchDto>>(key, ct);
        if (cached != null) return cached;

        var found = await ApplyScopeAsync(_db.Products.AsNoTracking(), new ProductListQuery { Q = text }, ct);
        var categories = await found.GroupBy(p => new { p.Category.NameUk, p.Category.NameEn })
            .Select(g => new { g.Key.NameUk, g.Key.NameEn, Count = g.Count() })
            .OrderByDescending(x => x.Count).ThenBy(x => x.NameUk).Take(take).ToListAsync(ct);
        var brands = await found.GroupBy(p => p.Brand.Name)
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count).ThenBy(x => x.Name).Take(take).ToListAsync(ct);

        var result = categories.Select(c => new RelatedSearchDto(c.NameUk, c.NameEn))
            .Concat(brands.Select(b => new RelatedSearchDto(b.Name, b.Name)))
            .Where(r => !r.TextUk.Equals(text, StringComparison.OrdinalIgnoreCase) && !r.TextEn.Equals(text, StringComparison.OrdinalIgnoreCase))
            .Take(take).ToList();

        await _cache.SetAsync(key, result, TimeSpan.FromMinutes(5), ct);
        return result;
    }

    /// <summary>Порівняння 2-4 товарів: картки + таблиця характеристик (IsDifferent - рядок, де значення відрізняються).</summary>
    [HttpGet("compare")]
    public async Task<ActionResult<CompareResponse>> Compare([FromQuery] List<Guid>? ids, CancellationToken ct)
    {
        var requested = (ids ?? new List<Guid>()).Distinct().ToList();
        if (requested.Count is < 2 or > MaxCompare) return Fail(400, "Для порівняння виберіть від 2 до 4 товарів.", "COMPARE_COUNT");

        var products = await ProductProjections.ByIdsAsync(_db, requested, ct);
        var found = products.Select(p => p.Id).ToList();
        var values = await _db.ProductAttributeValues.AsNoTracking()
            .Where(a => found.Contains(a.ProductId))
            .Select(a => new
            {
                a.ProductId, a.ValueUk, a.ValueEn,
                a.AttributeDefinition.NameUk, a.AttributeDefinition.NameEn, a.AttributeDefinition.UnitUk, a.AttributeDefinition.UnitEn
            })
            .ToListAsync(ct);

        // групуємо за назвою: однакова характеристика в різних категоріях має бути одним рядком
        var rows = values.GroupBy(v => v.NameUk).OrderBy(g => g.Key).Select(g =>
        {
            var first = g.First();
            var cells = found.Select(id => g.Where(v => v.ProductId == id).Select(v => new CompareValueDto(v.ValueUk, v.ValueEn)).FirstOrDefault()).ToList();
            return new CompareRowDto(first.NameUk, first.NameEn, first.UnitUk, first.UnitEn, cells.Distinct().Count() > 1, cells);
        }).ToList();

        return new CompareResponse(products, rows);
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
            new BrandDto(product.Brand.Id, product.Brand.Name, product.Brand.Slug, product.Brand.LogoUrl, product.Brand.IsFeatured),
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
            questionsCount, product.ShortDescriptionUk, product.ShortDescriptionEn);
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

    /// <summary>Галочки категорій (кілька одразу, разом з підкатегоріями).</summary>
    private async Task<IQueryable<Product>> ApplyCategoryFacetAsync(IQueryable<Product> q, ProductListQuery f, CancellationToken ct)
    {
        if (f.CategoryIds is not { Count: > 0 }) return q;
        var all = await CategoryTreeHelper.GetAllAsync(_db, _cache, ct);
        var ids = f.CategoryIds.SelectMany(id => CategoryTreeHelper.DescendantIds(all, id)).Distinct().ToList();
        return q.Where(p => ids.Contains(p.CategoryId));
    }

    /// <summary>Товари, які самі досягають найнижчого порогу безкоштовної доставки (самовивіз не враховується).</summary>
    private async Task<IQueryable<Product>> ApplyFreeDeliveryAsync(IQueryable<Product> q, CancellationToken ct)
    {
        var thresholds = await _db.DeliveryTariffs.AsNoTracking()
            .Where(t => t.IsActive && t.DeliveryMethod != DeliveryMethod.SelfPickup && (t.Price == 0 || t.FreeFrom != null))
            .Select(t => t.Price == 0 ? 0m : t.FreeFrom!.Value)
            .ToListAsync(ct);
        if (thresholds.Count == 0) return q.Where(p => false);

        var from = thresholds.Min();
        return q.Where(p => p.Variants.Any(v => v.StockQuantity > 0 && v.Price >= from));
    }

    /// <summary>Фільтри: бренд, продавець, ціна, наявність, акція, характеристики.</summary>
    private static IQueryable<Product> ApplyFacets(IQueryable<Product> q, ProductListQuery f)
    {
        if (f.BrandIds is { Count: > 0 })
        {
            var brandIds = f.BrandIds;
            q = q.Where(p => brandIds.Contains(p.BrandId));
        }

        if (f.BrandSlugs is { Count: > 0 })
        {
            var brandSlugs = f.BrandSlugs;
            q = q.Where(p => brandSlugs.Contains(p.Brand.Slug));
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

        if (f.Colors is { Count: > 0 })
        {
            var colors = f.Colors;
            q = q.Where(p => p.AttributeValues.Any(a => a.AttributeDefinition.IsColor && colors.Contains(a.ValueEn)));
        }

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
        "price_asc" => q.OrderBy(p => p.Variants.OrderByDescending(v => v.StockQuantity > 0).ThenBy(v => v.Price).ThenBy(v => v.Id).Select(v => (decimal?)v.Price).FirstOrDefault()).ThenBy(p => p.Id),
        "price_desc" => q.OrderByDescending(p => p.Variants.OrderByDescending(v => v.StockQuantity > 0).ThenBy(v => v.Price).ThenBy(v => v.Id).Select(v => (decimal?)v.Price).FirstOrDefault()).ThenBy(p => p.Id),
        "newest" => q.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id),
        "rating" => q.OrderByDescending(p => p.AverageRating).ThenByDescending(p => p.ReviewsCount).ThenBy(p => p.Id),
        _ => q.OrderByDescending(p => p.SalesCount).ThenBy(p => p.Id)
    };

    private static string CacheKeyOf(ProductListQuery f) => string.Join("|",
        f.Q?.Trim().ToLowerInvariant(), f.CategoryId, f.CategorySlug,
        string.Join(",", (f.BrandIds ?? new()).Order()), string.Join(",", (f.BrandSlugs ?? new()).Order()), string.Join(",", (f.SellerIds ?? new()).Order()),
        f.MinPrice, f.MaxPrice, f.InStock, f.OnSale, f.MinRating, f.FreeDelivery,
        string.Join(",", (f.CategoryIds ?? new()).Order()),
        string.Join(",", (f.Attr ?? new()).Order()), string.Join(",", (f.Colors ?? new()).Order()), f.Sort);
}
