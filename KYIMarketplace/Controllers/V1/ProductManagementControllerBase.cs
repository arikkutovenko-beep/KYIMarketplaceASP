namespace KYIMarketplace.Controllers.V1;

/// <summary>
/// Спільна логіка CRUD товарів для адміністратора (api/v1/admin/products) та продавця (api/v1/seller/products).
/// Продавець бачить і змінює лише власні товари; адмін - усі.
/// </summary>
public abstract class ProductManagementControllerBase : ApiControllerBase
{
    private const int MaxImagesPerVariant = 10;

    protected readonly IApplicationDbContext Db;
    protected readonly IFileStorageService Storage;
    protected readonly ICacheService Cache;

    protected ProductManagementControllerBase(IApplicationDbContext db, IFileStorageService storage, ICacheService cache)
    {
        Db = db;
        Storage = storage;
        Cache = cache;
    }

    protected abstract bool IsAdminScope { get; }

    /// <summary>Id продавця, чиїми товарами обмежений доступ (null - без обмежень, лише для адміна).</summary>
    protected abstract Task<Guid?> ResolveSellerScopeAsync(CancellationToken ct);

    private async Task<(Guid? Scope, ObjectResult? Error)> ScopeAsync(CancellationToken ct)
    {
        var scope = await ResolveSellerScopeAsync(ct);
        if (!IsAdminScope && scope == null) return (null, Fail(403, "Профіль продавця не знайдено.", "SELLER_NOT_FOUND"));
        return (scope, null);
    }

    private IQueryable<Product> Scoped(Guid? scope)
    {
        var q = Db.Products.AsQueryable();
        if (scope != null)
        {
            var sid = scope.Value;
            q = q.Where(p => p.SellerId == sid);
        }

        return q;
    }

    // ---------- Список / деталі ----------

    [HttpGet]
    public async Task<ActionResult<PaginatedList<ManagedProductListItemDto>>> List([FromQuery] ManagedProductQuery f, CancellationToken ct)
    {
        var (scope, error) = await ScopeAsync(ct);
        if (error != null) return error;
        var (page, size) = Paging(f.Page, f.PageSize);

        var q = Scoped(scope).AsNoTracking();
        if (scope == null && f.SellerId != null) q = q.Where(p => p.SellerId == f.SellerId);
        if (f.CategoryId != null) q = q.Where(p => p.CategoryId == f.CategoryId);
        if (f.IsActive != null) q = q.Where(p => p.IsActive == f.IsActive);

        foreach (var term in SearchHelper.Tokenize(f.Q))
        {
            var pattern = $"%{SearchHelper.EscapeLike(term)}%";
            q = q.Where(p => EF.Functions.ILike(p.NameUk, pattern) || EF.Functions.ILike(p.NameEn, pattern)
                             || p.Variants.Any(v => EF.Functions.ILike(v.Sku, pattern)));
        }

        var projected = q.OrderByDescending(p => p.CreatedAt).Select(p => new ManagedProductListItemDto(
            p.Id, p.Slug, p.NameUk,
            p.Variants.SelectMany(v => v.Images).OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(),
            p.Category.NameUk, p.Brand.Name, p.Seller.Name,
            p.Variants.Min(v => (decimal?)v.Price),
            p.Variants.Sum(v => v.StockQuantity),
            p.IsActive, p.CreatedAt, p.SalesCount, p.AverageRating));

        return await PaginatedList<ManagedProductListItemDto>.CreateAsync(projected, page, size, ct);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ManagedProductDto>> GetById(Guid id, CancellationToken ct)
    {
        var (scope, error) = await ScopeAsync(ct);
        if (error != null) return error;

        var dto = await LoadDtoAsync(scope, id, ct);
        if (dto == null) return Fail(404, "Товар не знайдено.");
        return dto;
    }

    // ---------- Створення / редагування ----------

    [HttpPost]
    public async Task<ActionResult<ManagedProductDto>> Create([FromBody] CreateProductRequest r, CancellationToken ct)
    {
        var (scope, error) = await ScopeAsync(ct);
        if (error != null) return error;

        Guid? sellerId = scope ?? r.SellerId
            ?? await Db.Sellers.Where(s => s.IsOfficialPlatform).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        if (sellerId == null) return Fail(400, "Вкажіть продавця (sellerId).");
        if (scope == null && !await Db.Sellers.AnyAsync(s => s.Id == sellerId, ct)) return Fail(400, "Продавця не знайдено.");

        var refError = await ValidateRefsAsync(r.CategoryId, r.BrandId, r.Attributes, ct);
        if (refError != null) return refError;

        var variantError = await ValidateVariantsAsync(r.Variants, null, ct);
        if (variantError != null) return variantError;

        var slug = await SlugHelper.EnsureUniqueAsync(SlugHelper.Generate(r.NameUk),
            s => Db.Products.IgnoreQueryFilters().AnyAsync(p => p.Slug == s, ct));

        var product = new Product
        {
            NameUk = r.NameUk.Trim(),
            NameEn = string.IsNullOrWhiteSpace(r.NameEn) ? r.NameUk.Trim() : r.NameEn.Trim(),
            Slug = slug,
            DescriptionUk = r.DescriptionUk?.Trim() ?? string.Empty,
            DescriptionEn = string.IsNullOrWhiteSpace(r.DescriptionEn) ? (r.DescriptionUk?.Trim() ?? string.Empty) : r.DescriptionEn.Trim(),
            ShortDescriptionUk = Clean(r.ShortDescriptionUk),
            ShortDescriptionEn = Clean(r.ShortDescriptionEn) ?? Clean(r.ShortDescriptionUk),
            CategoryId = r.CategoryId,
            BrandId = r.BrandId,
            SellerId = sellerId.Value,
            IsActive = r.IsActive
        };

        foreach (var v in BuildVariants(r.Variants)) product.Variants.Add(v);
        foreach (var a in BuildAttributes(r.Attributes)) product.AttributeValues.Add(a);

        Db.Products.Add(product);
        await Db.SaveChangesAsync(ct);
        await ProductCache.BumpAsync(Cache, ct);

        return CreatedAtAction(nameof(GetById), new { id = product.Id }, await LoadDtoAsync(scope, product.Id, ct));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ManagedProductDto>> Update(Guid id, [FromBody] UpdateProductRequest r, CancellationToken ct)
    {
        var (scope, error) = await ScopeAsync(ct);
        if (error != null) return error;

        var product = await Scoped(scope).Include(p => p.AttributeValues).FirstOrDefaultAsync(p => p.Id == id, ct);
        if (product == null) return Fail(404, "Товар не знайдено.");

        var refError = await ValidateRefsAsync(r.CategoryId, r.BrandId, r.Attributes, ct);
        if (refError != null) return refError;

        product.NameUk = r.NameUk.Trim();
        product.NameEn = string.IsNullOrWhiteSpace(r.NameEn) ? product.NameUk : r.NameEn.Trim();
        product.DescriptionUk = r.DescriptionUk?.Trim() ?? string.Empty;
        product.DescriptionEn = string.IsNullOrWhiteSpace(r.DescriptionEn) ? product.DescriptionUk : r.DescriptionEn.Trim();
        if (r.ShortDescriptionUk != null)
        {
            product.ShortDescriptionUk = Clean(r.ShortDescriptionUk);
            product.ShortDescriptionEn = Clean(r.ShortDescriptionEn) ?? product.ShortDescriptionUk;
        }
        else if (r.ShortDescriptionEn != null)
        {
            product.ShortDescriptionEn = Clean(r.ShortDescriptionEn) ?? product.ShortDescriptionUk;
        }

        product.CategoryId = r.CategoryId;
        product.BrandId = r.BrandId;
        product.IsActive = r.IsActive;

        if (r.Attributes != null)
        {
            Db.ProductAttributeValues.RemoveRange(product.AttributeValues);
            foreach (var a in BuildAttributes(r.Attributes))
            {
                a.ProductId = product.Id;
                Db.ProductAttributeValues.Add(a);
            }
        }

        await Db.SaveChangesAsync(ct);
        await ProductCache.BumpAsync(Cache, ct);
        var dto = await LoadDtoAsync(scope, id, ct);
        if (dto == null) return Fail(404, "Товар не знайдено.");
        return dto;
    }

    [HttpPatch("{id:guid}/active")]
    public async Task<IActionResult> SetActive(Guid id, [FromBody] SetActiveRequest r, CancellationToken ct)
    {
        var (scope, error) = await ScopeAsync(ct);
        if (error != null) return error;

        var product = await Scoped(scope).FirstOrDefaultAsync(p => p.Id == id, ct);
        if (product == null) return Fail(404, "Товар не знайдено.");

        product.IsActive = r.IsActive;
        await Db.SaveChangesAsync(ct);
        await ProductCache.BumpAsync(Cache, ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var (scope, error) = await ScopeAsync(ct);
        if (error != null) return error;

        var product = await Scoped(scope).Include(p => p.Variants).FirstOrDefaultAsync(p => p.Id == id, ct);
        if (product == null) return Fail(404, "Товар не знайдено.");

        // soft delete: історія замовлень зберігає знімки назв/цін
        product.IsDeleted = true;
        foreach (var v in product.Variants) v.IsDeleted = true;
        await Db.SaveChangesAsync(ct);
        await ProductCache.BumpAsync(Cache, ct);
        return NoContent();
    }

    // ---------- Варіанти ----------

    [HttpPost("{id:guid}/variants")]
    public async Task<ActionResult<VariantDto>> AddVariant(Guid id, [FromBody] VariantInput r, CancellationToken ct)
    {
        var (scope, error) = await ScopeAsync(ct);
        if (error != null) return error;

        var product = await Scoped(scope).Include(p => p.Variants).FirstOrDefaultAsync(p => p.Id == id, ct);
        if (product == null) return Fail(404, "Товар не знайдено.");

        var variantError = await ValidateVariantsAsync(new List<VariantInput> { r }, null, ct);
        if (variantError != null) return variantError;

        var variant = BuildVariants(new List<VariantInput> { r })[0];
        variant.ProductId = id;
        variant.IsDefault = r.IsDefault || product.Variants.Count == 0;
        if (variant.IsDefault) foreach (var other in product.Variants) other.IsDefault = false;

        Db.ProductVariants.Add(variant);
        await Db.SaveChangesAsync(ct);
        await ProductCache.BumpAsync(Cache, ct);
        return StatusCode(StatusCodes.Status201Created, ToDto(variant));
    }

    [HttpPut("{id:guid}/variants/{variantId:guid}")]
    public async Task<ActionResult<VariantDto>> UpdateVariant(Guid id, Guid variantId, [FromBody] VariantInput r, CancellationToken ct)
    {
        var (scope, error) = await ScopeAsync(ct);
        if (error != null) return error;
        if (!await Scoped(scope).AnyAsync(p => p.Id == id, ct)) return Fail(404, "Товар не знайдено.");

        var variants = await Db.ProductVariants.Include(v => v.Images).Where(v => v.ProductId == id).ToListAsync(ct);
        var variant = variants.FirstOrDefault(v => v.Id == variantId);
        if (variant == null) return Fail(404, "Варіант не знайдено.");

        var variantError = await ValidateVariantsAsync(new List<VariantInput> { r }, variantId, ct);
        if (variantError != null) return variantError;

        variant.Sku = r.Sku.Trim();
        variant.VariantNameUk = r.VariantNameUk?.Trim() ?? string.Empty;
        variant.VariantNameEn = string.IsNullOrWhiteSpace(r.VariantNameEn) ? variant.VariantNameUk : r.VariantNameEn.Trim();
        variant.Price = r.Price;
        variant.OldPrice = r.OldPrice;
        variant.StockQuantity = r.StockQuantity;

        if (r.IsDefault && !variant.IsDefault)
        {
            foreach (var other in variants) other.IsDefault = false;
            variant.IsDefault = true;
        }

        await Db.SaveChangesAsync(ct);
        await ProductCache.BumpAsync(Cache, ct);
        return ToDto(variant);
    }

    [HttpDelete("{id:guid}/variants/{variantId:guid}")]
    public async Task<IActionResult> DeleteVariant(Guid id, Guid variantId, CancellationToken ct)
    {
        var (scope, error) = await ScopeAsync(ct);
        if (error != null) return error;
        if (!await Scoped(scope).AnyAsync(p => p.Id == id, ct)) return Fail(404, "Товар не знайдено.");

        var variants = await Db.ProductVariants.Where(v => v.ProductId == id).ToListAsync(ct);
        var variant = variants.FirstOrDefault(v => v.Id == variantId);
        if (variant == null) return Fail(404, "Варіант не знайдено.");
        if (variants.Count == 1) return Fail(409, "Не можна видалити єдиний варіант товару.");

        variant.IsDeleted = true;
        if (variant.IsDefault)
        {
            variant.IsDefault = false;
            variants.First(v => v.Id != variantId).IsDefault = true;
        }

        await Db.SaveChangesAsync(ct);
        await ProductCache.BumpAsync(Cache, ct);
        return NoContent();
    }

    // ---------- Зображення (Blob/S3 storage) ----------

    [HttpPost("{id:guid}/variants/{variantId:guid}/images")]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<List<ImageDto>>> UploadImages(
        Guid id, Guid variantId, [FromForm] List<IFormFile> files, [FromForm] bool setMain, CancellationToken ct)
    {
        var (scope, error) = await ScopeAsync(ct);
        if (error != null) return error;
        if (!await Scoped(scope).AnyAsync(p => p.Id == id, ct)) return Fail(404, "Товар не знайдено.");

        var variant = await Db.ProductVariants.Include(v => v.Images)
            .FirstOrDefaultAsync(v => v.Id == variantId && v.ProductId == id, ct);
        if (variant == null) return Fail(404, "Варіант не знайдено.");

        if (files.Count == 0) return Fail(400, "Додайте хоча б один файл.");
        if (variant.Images.Count + files.Count > MaxImagesPerVariant)
            return Fail(400, $"Максимум {MaxImagesPerVariant} зображень на варіант.");
        foreach (var f in files)
        {
            var validation = ImageUploadHelper.Validate(f);
            if (validation != null) return Fail(400, validation);
        }

        var nextOrder = variant.Images.Count == 0 ? 0 : variant.Images.Max(i => i.SortOrder) + 1;
        var hasMain = variant.Images.Any(i => i.IsMain);
        var created = new List<ProductImage>();

        foreach (var f in files)
        {
            var isMain = !hasMain || (setMain && created.Count == 0);
            if (isMain) foreach (var old in variant.Images) old.IsMain = false;

            var image = new ProductImage
            {
                ProductVariantId = variantId,
                Url = await ImageUploadHelper.UploadAsync(Storage, f, $"products/{id}", ct),
                IsMain = isMain,
                SortOrder = nextOrder++
            };
            hasMain = true;
            created.Add(image);
            Db.ProductImages.Add(image);
        }

        await Db.SaveChangesAsync(ct);
        await ProductCache.BumpAsync(Cache, ct);
        return StatusCode(StatusCodes.Status201Created, created.Select(i => new ImageDto(i.Id, i.Url, i.IsMain, i.SortOrder)).ToList());
    }

    [HttpPut("{id:guid}/variants/{variantId:guid}/images/{imageId:guid}/main")]
    public async Task<IActionResult> SetMainImage(Guid id, Guid variantId, Guid imageId, CancellationToken ct)
    {
        var (scope, error) = await ScopeAsync(ct);
        if (error != null) return error;
        if (!await Scoped(scope).AnyAsync(p => p.Id == id, ct)) return Fail(404, "Товар не знайдено.");

        var images = await Db.ProductImages.Where(i => i.ProductVariantId == variantId && i.ProductVariant.ProductId == id).ToListAsync(ct);
        if (images.All(i => i.Id != imageId)) return Fail(404, "Зображення не знайдено.");

        foreach (var i in images) i.IsMain = i.Id == imageId;
        await Db.SaveChangesAsync(ct);
        await ProductCache.BumpAsync(Cache, ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}/variants/{variantId:guid}/images/{imageId:guid}")]
    public async Task<IActionResult> DeleteImage(Guid id, Guid variantId, Guid imageId, CancellationToken ct)
    {
        var (scope, error) = await ScopeAsync(ct);
        if (error != null) return error;
        if (!await Scoped(scope).AnyAsync(p => p.Id == id, ct)) return Fail(404, "Товар не знайдено.");

        var images = await Db.ProductImages
            .Where(i => i.ProductVariantId == variantId && i.ProductVariant.ProductId == id)
            .OrderBy(i => i.SortOrder).ToListAsync(ct);
        var image = images.FirstOrDefault(i => i.Id == imageId);
        if (image == null) return Fail(404, "Зображення не знайдено.");

        image.IsDeleted = true;
        if (image.IsMain)
        {
            image.IsMain = false;
            var next = images.FirstOrDefault(i => i.Id != imageId);
            if (next != null) next.IsMain = true;
        }

        await Db.SaveChangesAsync(ct);
        await ImageUploadHelper.TryDeleteAsync(Storage, image.Url, ct);
        await ProductCache.BumpAsync(Cache, ct);
        return NoContent();
    }

    // ---------- helpers ----------

    private async Task<ObjectResult?> ValidateRefsAsync(Guid categoryId, Guid brandId, List<ProductAttributeInput>? attributes, CancellationToken ct)
    {
        var all = await CategoryTreeHelper.GetAllAsync(Db, Cache, ct);
        if (all.All(c => c.Id != categoryId)) return Fail(400, "Категорію не знайдено.", "CATEGORY_NOT_FOUND");
        if (!await Db.Brands.AnyAsync(b => b.Id == brandId, ct)) return Fail(400, "Бренд не знайдено.", "BRAND_NOT_FOUND");

        if (attributes is { Count: > 0 })
        {
            if (attributes.Select(a => a.AttributeDefinitionId).Distinct().Count() != attributes.Count)
                return Fail(400, "Характеристики містять дублікати.");

            var allowed = CategoryTreeHelper.Chain(all, categoryId).Select(c => c.Id).ToList();
            var defIds = attributes.Select(a => a.AttributeDefinitionId).ToList();
            var valid = await Db.AttributeDefinitions.CountAsync(d => defIds.Contains(d.Id) && allowed.Contains(d.CategoryId), ct);
            if (valid != defIds.Count) return Fail(400, "Деякі характеристики не належать до цієї категорії.", "INVALID_ATTRIBUTES");
        }

        return null;
    }

    private async Task<ObjectResult?> ValidateVariantsAsync(List<VariantInput> inputs, Guid? excludeVariantId, CancellationToken ct)
    {
        var skus = inputs.Select(v => v.Sku.Trim()).ToList();
        if (skus.Distinct(StringComparer.OrdinalIgnoreCase).Count() != skus.Count)
            return Fail(400, "Артикули варіантів мають бути унікальними.", "DUPLICATE_SKU");

        foreach (var v in inputs)
        {
            if (v.OldPrice != null && v.OldPrice <= v.Price)
                return Fail(400, "Стара ціна має бути більшою за поточну.", "INVALID_OLD_PRICE");
        }

        var taken = await Db.ProductVariants.IgnoreQueryFilters()
            .Where(v => skus.Contains(v.Sku) && (excludeVariantId == null || v.Id != excludeVariantId))
            .Select(v => v.Sku).ToListAsync(ct);
        if (taken.Count > 0) return Fail(409, $"Артикул вже використовується: {string.Join(", ", taken)}.", "SKU_TAKEN");

        return null;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static List<ProductVariant> BuildVariants(List<VariantInput> inputs)
    {
        var defaultIndex = inputs.FindIndex(v => v.IsDefault);
        if (defaultIndex < 0) defaultIndex = 0;

        return inputs.Select((v, i) =>
        {
            var nameUk = v.VariantNameUk?.Trim() ?? string.Empty;
            return new ProductVariant
            {
                Sku = v.Sku.Trim(),
                VariantNameUk = nameUk,
                VariantNameEn = string.IsNullOrWhiteSpace(v.VariantNameEn) ? nameUk : v.VariantNameEn.Trim(),
                Price = v.Price,
                OldPrice = v.OldPrice,
                StockQuantity = v.StockQuantity,
                IsDefault = i == defaultIndex
            };
        }).ToList();
    }

    private static List<ProductAttributeValue> BuildAttributes(List<ProductAttributeInput>? inputs) =>
        (inputs ?? new List<ProductAttributeInput>()).Select(a => new ProductAttributeValue
        {
            AttributeDefinitionId = a.AttributeDefinitionId,
            ValueUk = a.ValueUk.Trim(),
            ValueEn = string.IsNullOrWhiteSpace(a.ValueEn) ? a.ValueUk.Trim() : a.ValueEn.Trim()
        }).ToList();

    private static VariantDto ToDto(ProductVariant v) =>
        new(v.Id, v.Sku, v.VariantNameUk, v.VariantNameEn, v.Price, v.OldPrice, v.StockQuantity, v.IsDefault,
            v.Images.OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder)
                .Select(i => new ImageDto(i.Id, i.Url, i.IsMain, i.SortOrder)).ToList());

    private async Task<ManagedProductDto?> LoadDtoAsync(Guid? scope, Guid id, CancellationToken ct)
    {
        var p = await Scoped(scope).AsNoTracking().AsSplitQuery()
            .Include(x => x.Variants).ThenInclude(v => v.Images)
            .Include(x => x.AttributeValues).ThenInclude(a => a.AttributeDefinition)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null) return null;

        return new ManagedProductDto(
            p.Id, p.Slug, p.NameUk, p.NameEn, p.DescriptionUk, p.DescriptionEn, p.CategoryId, p.BrandId, p.SellerId,
            p.IsActive, p.SalesCount, p.AverageRating, p.ReviewsCount, p.CreatedAt,
            p.Variants.OrderByDescending(v => v.IsDefault).ThenBy(v => v.Price).Select(ToDto).ToList(),
            p.AttributeValues.OrderBy(a => a.AttributeDefinition.NameUk)
                .Select(a => new ProductAttributeDto(a.AttributeDefinitionId, a.AttributeDefinition.NameUk, a.AttributeDefinition.NameEn,
                    a.AttributeDefinition.UnitUk, a.AttributeDefinition.UnitEn, a.ValueUk, a.ValueEn)).ToList(),
            p.ShortDescriptionUk, p.ShortDescriptionEn);
    }
}
