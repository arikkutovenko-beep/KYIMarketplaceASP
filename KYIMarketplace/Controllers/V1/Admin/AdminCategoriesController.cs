namespace KYIMarketplace.Controllers.V1.Admin;

[Authorize(Roles = "Admin")]
[Route("api/v1/admin/categories")]
public class AdminCategoriesController : ApiControllerBase
{
    private readonly IApplicationDbContext _db;
    private readonly ICacheService _cache;
    private readonly IFileStorageService _storage;

    public AdminCategoriesController(IApplicationDbContext db, ICacheService cache, IFileStorageService storage)
    {
        _db = db;
        _cache = cache;
        _storage = storage;
    }

    private async Task InvalidateAsync(CancellationToken ct)
    {
        await CategoryTreeHelper.InvalidateAsync(_cache, ct);
        await _cache.RemoveAsync(CategoriesController.TreeKey, ct);
        await ProductCache.BumpAsync(_cache, ct);
    }

    private static AdminCategoryDto ToDto(Category c) =>
        new(c.Id, c.NameUk, c.NameEn, c.Slug, c.IconUrl, c.DisplayOrder, c.ParentCategoryId, c.ImageUrl, c.IsPopular);

    /// <summary>Плоский список усіх категорій (для таблиці/дерева в адмінці).</summary>
    [HttpGet]
    public async Task<ActionResult<List<AdminCategoryDto>>> GetAll(CancellationToken ct) =>
        await _db.Categories.AsNoTracking()
            .OrderBy(c => c.DisplayOrder).ThenBy(c => c.NameUk)
            .Select(c => new AdminCategoryDto(c.Id, c.NameUk, c.NameEn, c.Slug, c.IconUrl, c.DisplayOrder, c.ParentCategoryId, c.ImageUrl, c.IsPopular))
            .ToListAsync(ct);

    [HttpPost]
    public async Task<ActionResult<AdminCategoryDto>> Create([FromBody] CategoryRequest r, CancellationToken ct)
    {
        if (r.ParentCategoryId != null && !await _db.Categories.AnyAsync(c => c.Id == r.ParentCategoryId, ct))
            return Fail(400, "Батьківську категорію не знайдено.");

        var parentId = r.ParentCategoryId;
        var order = r.DisplayOrder ?? (await _db.Categories.Where(c => c.ParentCategoryId == parentId)
            .Select(c => (int?)c.DisplayOrder).MaxAsync(ct) ?? -1) + 1;

        var slug = await SlugHelper.EnsureUniqueAsync(SlugHelper.Generate(r.NameUk),
            s => _db.Categories.IgnoreQueryFilters().AnyAsync(c => c.Slug == s, ct));

        var category = new Category
        {
            NameUk = r.NameUk.Trim(),
            NameEn = string.IsNullOrWhiteSpace(r.NameEn) ? r.NameUk.Trim() : r.NameEn.Trim(),
            Slug = slug,
            ParentCategoryId = parentId,
            DisplayOrder = order,
            IsPopular = r.IsPopular ?? false
        };
        _db.Categories.Add(category);
        await _db.SaveChangesAsync(ct);
        await InvalidateAsync(ct);

        return StatusCode(StatusCodes.Status201Created, ToDto(category));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<AdminCategoryDto>> Update(Guid id, [FromBody] CategoryRequest r, CancellationToken ct)
    {
        var category = await _db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (category == null) return Fail(404, "Категорію не знайдено.");

        if (r.ParentCategoryId != category.ParentCategoryId)
        {
            if (r.ParentCategoryId != null)
            {
                var all = await CategoryTreeHelper.GetAllAsync(_db, _cache, ct);
                // батьком не може бути сама категорія чи її нащадок (цикл)
                if (CategoryTreeHelper.DescendantIds(all, id).Contains(r.ParentCategoryId.Value))
                    return Fail(409, "Неможливо перемістити категорію всередину самої себе.", "CATEGORY_CYCLE");
                if (all.All(c => c.Id != r.ParentCategoryId)) return Fail(400, "Батьківську категорію не знайдено.");
            }

            category.ParentCategoryId = r.ParentCategoryId;
        }

        category.NameUk = r.NameUk.Trim();
        category.NameEn = string.IsNullOrWhiteSpace(r.NameEn) ? category.NameUk : r.NameEn.Trim();
        if (r.DisplayOrder != null) category.DisplayOrder = r.DisplayOrder.Value;
        if (r.IsPopular != null) category.IsPopular = r.IsPopular.Value;

        await _db.SaveChangesAsync(ct);
        await InvalidateAsync(ct);
        return ToDto(category);
    }

    /// <summary>Зміна порядку: масив { id, displayOrder }.</summary>
    [HttpPut("reorder")]
    public async Task<IActionResult> Reorder([FromBody] List<ReorderItem> items, CancellationToken ct)
    {
        if (items.Count == 0) return NoContent();

        var ids = items.Select(i => i.Id).ToList();
        var categories = await _db.Categories.Where(c => ids.Contains(c.Id)).ToListAsync(ct);
        foreach (var c in categories) c.DisplayOrder = items.First(i => i.Id == c.Id).DisplayOrder;

        await _db.SaveChangesAsync(ct);
        await InvalidateAsync(ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/icon")]
    public async Task<ActionResult<AdminCategoryDto>> UploadIcon(Guid id, IFormFile file, CancellationToken ct)
    {
        var error = ImageUploadHelper.Validate(file);
        if (error != null) return Fail(400, error);

        var category = await _db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (category == null) return Fail(404, "Категорію не знайдено.");

        var old = category.IconUrl;
        category.IconUrl = await ImageUploadHelper.UploadAsync(_storage, file, "categories", ct);
        await _db.SaveChangesAsync(ct);
        await ImageUploadHelper.TryDeleteAsync(_storage, old, ct);
        await InvalidateAsync(ct);
        return ToDto(category);
    }

    /// <summary>Велике фото для блоку "Популярні категорії".</summary>
    [HttpPost("{id:guid}/image")]
    public async Task<ActionResult<AdminCategoryDto>> UploadImage(Guid id, IFormFile file, CancellationToken ct)
    {
        var error = ImageUploadHelper.Validate(file);
        if (error != null) return Fail(400, error);

        var category = await _db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (category == null) return Fail(404, "Категорію не знайдено.");

        var old = category.ImageUrl;
        category.ImageUrl = await ImageUploadHelper.UploadAsync(_storage, file, "categories", ct);
        await _db.SaveChangesAsync(ct);
        await ImageUploadHelper.TryDeleteAsync(_storage, old, ct);
        await InvalidateAsync(ct);
        return ToDto(category);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var category = await _db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (category == null) return Fail(404, "Категорію не знайдено.");

        if (await _db.Categories.AnyAsync(c => c.ParentCategoryId == id, ct))
            return Fail(409, "Спочатку видаліть або перемістіть підкатегорії.", "HAS_CHILDREN");
        if (await _db.Products.AnyAsync(p => p.CategoryId == id, ct))
            return Fail(409, "У категорії є товари - перемістіть їх перед видаленням.", "HAS_PRODUCTS");

        category.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await InvalidateAsync(ct);
        return NoContent();
    }

    // ---------- Характеристики категорії (для карток товарів і фільтрів) ----------

    [HttpGet("{id:guid}/attributes")]
    public async Task<ActionResult<List<AttributeDefinitionDto>>> GetAttributes(Guid id, CancellationToken ct) =>
        await _db.AttributeDefinitions.AsNoTracking().Where(a => a.CategoryId == id).OrderBy(a => a.NameUk)
            .Select(a => new AttributeDefinitionDto(a.Id, a.NameUk, a.NameEn, a.UnitUk, a.UnitEn, a.IsFilterable, a.IsColor))
            .ToListAsync(ct);

    [HttpPost("{id:guid}/attributes")]
    public async Task<ActionResult<AttributeDefinitionDto>> AddAttribute(Guid id, [FromBody] AttributeDefinitionRequest r, CancellationToken ct)
    {
        if (!await _db.Categories.AnyAsync(c => c.Id == id, ct)) return Fail(404, "Категорію не знайдено.");

        var attr = new AttributeDefinition
        {
            CategoryId = id,
            NameUk = r.NameUk.Trim(),
            NameEn = string.IsNullOrWhiteSpace(r.NameEn) ? r.NameUk.Trim() : r.NameEn.Trim(),
            UnitUk = r.UnitUk?.Trim(),
            UnitEn = string.IsNullOrWhiteSpace(r.UnitEn) ? r.UnitUk?.Trim() : r.UnitEn.Trim(),
            IsFilterable = r.IsFilterable,
            IsColor = r.IsColor
        };
        _db.AttributeDefinitions.Add(attr);
        await _db.SaveChangesAsync(ct);
        await ProductCache.BumpAsync(_cache, ct);

        return StatusCode(StatusCodes.Status201Created,
            new AttributeDefinitionDto(attr.Id, attr.NameUk, attr.NameEn, attr.UnitUk, attr.UnitEn, attr.IsFilterable, attr.IsColor));
    }

    [HttpPut("attributes/{attributeId:guid}")]
    public async Task<ActionResult<AttributeDefinitionDto>> UpdateAttribute(Guid attributeId, [FromBody] AttributeDefinitionRequest r, CancellationToken ct)
    {
        var attr = await _db.AttributeDefinitions.FirstOrDefaultAsync(a => a.Id == attributeId, ct);
        if (attr == null) return Fail(404, "Характеристику не знайдено.");

        attr.NameUk = r.NameUk.Trim();
        attr.NameEn = string.IsNullOrWhiteSpace(r.NameEn) ? attr.NameUk : r.NameEn.Trim();
        attr.UnitUk = r.UnitUk?.Trim();
        attr.UnitEn = string.IsNullOrWhiteSpace(r.UnitEn) ? attr.UnitUk : r.UnitEn.Trim();
        attr.IsFilterable = r.IsFilterable;
        attr.IsColor = r.IsColor;

        await _db.SaveChangesAsync(ct);
        await ProductCache.BumpAsync(_cache, ct);
        return new AttributeDefinitionDto(attr.Id, attr.NameUk, attr.NameEn, attr.UnitUk, attr.UnitEn, attr.IsFilterable, attr.IsColor);
    }

    [HttpDelete("attributes/{attributeId:guid}")]
    public async Task<IActionResult> DeleteAttribute(Guid attributeId, CancellationToken ct)
    {
        var attr = await _db.AttributeDefinitions.FirstOrDefaultAsync(a => a.Id == attributeId, ct);
        if (attr == null) return Fail(404, "Характеристику не знайдено.");

        attr.IsDeleted = true;
        var values = await _db.ProductAttributeValues.Where(v => v.AttributeDefinitionId == attributeId).ToListAsync(ct);
        foreach (var v in values) v.IsDeleted = true;

        await _db.SaveChangesAsync(ct);
        await ProductCache.BumpAsync(_cache, ct);
        return NoContent();
    }
}
