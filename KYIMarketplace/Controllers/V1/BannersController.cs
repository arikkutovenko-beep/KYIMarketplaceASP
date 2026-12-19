namespace KYIMarketplace.Controllers.V1;

/// <summary>Публічні банери головної сторінки (керування - в AdminBannersController).</summary>
[Route("api/v1/banners")]
public class BannersController : ApiControllerBase
{
    public const string CacheKey = "banners:active:v2";

    private readonly IApplicationDbContext _db;
    private readonly ICacheService _cache;

    public BannersController(IApplicationDbContext db, ICacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    /// <summary>Активні банери; placement - лише для конкретного місця (Hero, Promo, Collection, Wide, Search).</summary>
    [HttpGet]
    public async Task<ActionResult<List<BannerDto>>> GetActive([FromQuery] BannerPlacement? placement, CancellationToken ct)
    {
        var all = await LoadActiveAsync(ct);
        return placement == null ? all : all.Where(b => b.Placement == placement).ToList();
    }

    private async Task<List<BannerDto>> LoadActiveAsync(CancellationToken ct)
    {
        var cached = await _cache.GetAsync<List<BannerDto>>(CacheKey, ct);
        if (cached != null) return cached;

        var list = await _db.Banners.AsNoTracking()
            .Where(b => b.IsActive)
            .OrderBy(b => b.SortOrder)
            .Select(BannerMapper.Projection)
            .ToListAsync(ct);

        await _cache.SetAsync(CacheKey, list, TimeSpan.FromMinutes(10), ct);
        return list;
    }
}
