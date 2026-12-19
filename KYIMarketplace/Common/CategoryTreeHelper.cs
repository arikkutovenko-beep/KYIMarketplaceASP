namespace KYIMarketplace.Common;

public static class CategoryTreeHelper
{
    private const string AllKey = "categories:all:v2";

    public static async Task<List<CategoryNode>> GetAllAsync(IApplicationDbContext db, ICacheService cache, CancellationToken ct)
    {
        var cached = await cache.GetAsync<List<CategoryNode>>(AllKey, ct);
        if (cached != null) return cached;

        var list = await db.Categories.AsNoTracking()
            .Select(c => new CategoryNode(c.Id, c.ParentCategoryId, c.NameUk, c.NameEn, c.Slug, c.IconUrl, c.DisplayOrder, c.ImageUrl, c.IsPopular))
            .ToListAsync(ct);

        await cache.SetAsync(AllKey, list, TimeSpan.FromMinutes(30), ct);
        return list;
    }

    public static Task InvalidateAsync(ICacheService cache, CancellationToken ct) => cache.RemoveAsync(AllKey, ct);

    /// <summary>Id категорії та всіх її підкатегорій.</summary>
    public static List<Guid> DescendantIds(List<CategoryNode> all, Guid rootId)
    {
        var lookup = all.ToLookup(c => c.ParentId);
        var visited = new HashSet<Guid> { rootId };
        var queue = new Queue<Guid>();
        queue.Enqueue(rootId);

        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            foreach (var child in lookup[id])
            {
                if (visited.Add(child.Id)) queue.Enqueue(child.Id);
            }
        }

        return visited.ToList();
    }

    /// <summary>Ланцюжок від кореня до категорії (включно).</summary>
    public static List<CategoryNode> Chain(List<CategoryNode> all, Guid id)
    {
        var byId = all.ToDictionary(c => c.Id);
        var chain = new List<CategoryNode>();
        byId.TryGetValue(id, out var current);
        var guard = 0;

        while (current != null && guard++ < 20)
        {
            chain.Insert(0, current);
            if (current.ParentId == null) break;
            byId.TryGetValue(current.ParentId.Value, out current);
        }

        return chain;
    }

    public static List<BreadcrumbDto> Breadcrumbs(List<CategoryNode> all, Guid id) =>
        Chain(all, id).Select(c => new BreadcrumbDto(c.Id, c.NameUk, c.NameEn, c.Slug)).ToList();

    public static List<CategoryDto> BuildTree(List<CategoryNode> all)
    {
        var lookup = all.ToLookup(c => c.ParentId);

        List<CategoryDto> Build(Guid? parent, int depth)
        {
            if (depth > 10) return new List<CategoryDto>();
            return lookup[parent]
                .OrderBy(c => c.DisplayOrder).ThenBy(c => c.NameUk)
                .Select(c => new CategoryDto(c.Id, c.NameUk, c.NameEn, c.Slug, c.IconUrl, c.DisplayOrder, Build(c.Id, depth + 1), c.ImageUrl, c.IsPopular))
                .ToList();
        }

        return Build(null, 0);
    }
}
