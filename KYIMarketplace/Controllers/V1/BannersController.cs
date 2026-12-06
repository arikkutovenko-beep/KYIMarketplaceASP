namespace KYIMarketplace.Controllers.V1;

/// <summary>Публічні банери головної сторінки (керування - в AdminBannersController).</summary>
[Route("api/v1/banners")]
public class BannersController : ApiControllerBase
{
    public const string CacheKey = "banners:active";

    private readonly IApplicationDbContext _db;
    private readonly ICacheService _cache;

    public BannersController(IApplicationDbContext db, ICacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    [HttpGet]
    public async Task<ActionResult<List<BannerDto>>> GetActive(CancellationToken ct)
    {
        var cached = await _cache.GetAsync<List<BannerDto>>(CacheKey, ct);
        if (cached != null) return cached;

        var list = await _db.Banners.AsNoTracking()
            .Where(b => b.IsActive)
            .OrderBy(b => b.SortOrder)
            .Select(b => new BannerDto(b.Id, b.TitleUk, b.TitleEn, b.ImageUrl, b.TargetUrl, b.SortOrder, b.IsActive))
            .ToListAsync(ct);

        await _cache.SetAsync(CacheKey, list, TimeSpan.FromMinutes(10), ct);
        return list;
    }
}
