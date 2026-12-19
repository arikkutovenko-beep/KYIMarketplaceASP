namespace KYIMarketplace.Controllers.V1;

[Route("api/v1/categories")]
public class CategoriesController : ApiControllerBase
{
    public const string TreeKey = "categories:tree:v2";

    private readonly IApplicationDbContext _db;
    private readonly ICacheService _cache;

    public CategoriesController(IApplicationDbContext db, ICacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    /// <summary>Повне дерево категорій (кешується в Redis).</summary>
    [HttpGet]
    public async Task<ActionResult<List<CategoryDto>>> GetTree(CancellationToken ct)
    {
        var cached = await _cache.GetAsync<List<CategoryDto>>(TreeKey, ct);
        if (cached != null) return cached;

        var all = await CategoryTreeHelper.GetAllAsync(_db, _cache, ct);
        var tree = CategoryTreeHelper.BuildTree(all);
        await _cache.SetAsync(TreeKey, tree, TimeSpan.FromMinutes(30), ct);
        return tree;
    }

    /// <summary>Блок "Популярні категорії" на головній. Якщо адмін нічого не позначив - показуємо кореневі категорії.</summary>
    [HttpGet("popular")]
    public async Task<ActionResult<List<CategoryDto>>> Popular([FromQuery] int take = 6, CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, 20);
        var all = await CategoryTreeHelper.GetAllAsync(_db, _cache, ct);
        var popular = all.Where(c => c.IsPopular).ToList();
        if (popular.Count == 0) popular = all.Where(c => c.ParentId == null).ToList();

        return popular.OrderBy(c => c.DisplayOrder).ThenBy(c => c.NameUk).Take(take)
            .Select(c => new CategoryDto(c.Id, c.NameUk, c.NameEn, c.Slug, c.IconUrl, c.DisplayOrder, new List<CategoryDto>(), c.ImageUrl, c.IsPopular))
            .ToList();
    }

    /// <summary>Категорія за id або slug: хлібні крихти, підкатегорії, характеристики для фільтрів.</summary>
    [HttpGet("{idOrSlug}")]
    public async Task<ActionResult<CategoryDetailsDto>> Get(string idOrSlug, CancellationToken ct)
    {
        var all = await CategoryTreeHelper.GetAllAsync(_db, _cache, ct);
        var node = Guid.TryParse(idOrSlug, out var id)
            ? all.FirstOrDefault(c => c.Id == id)
            : all.FirstOrDefault(c => c.Slug == idOrSlug);
        if (node == null) return Fail(404, "Категорію не знайдено.");

        var chainIds = CategoryTreeHelper.Chain(all, node.Id).Select(c => c.Id).ToList();
        var attributes = await _db.AttributeDefinitions.AsNoTracking()
            .Where(a => chainIds.Contains(a.CategoryId))
            .OrderBy(a => a.NameUk)
            .Select(a => new AttributeDefinitionDto(a.Id, a.NameUk, a.NameEn, a.UnitUk, a.UnitEn, a.IsFilterable, a.IsColor))
            .ToListAsync(ct);

        var directChildren = all.Where(c => c.ParentId == node.Id)
            .OrderBy(c => c.DisplayOrder).ThenBy(c => c.NameUk)
            .Select(c => new CategoryDto(c.Id, c.NameUk, c.NameEn, c.Slug, c.IconUrl, c.DisplayOrder, new List<CategoryDto>(), c.ImageUrl, c.IsPopular))
            .ToList();

        return new CategoryDetailsDto(node.Id, node.NameUk, node.NameEn, node.Slug, node.IconUrl, node.ParentId,
            CategoryTreeHelper.Breadcrumbs(all, node.Id), directChildren, attributes, node.ImageUrl);
    }
}
