namespace KYIMarketplace.Controllers.V1;

/// <summary>
/// Валюти відображення цін (перемикач UAH / USD у шапці сайту).
/// Ціни в API завжди в базовій валюті (UAH); фронтенд конвертує: price / rateToBase.
/// </summary>
[Route("api/v1/currencies")]
public class CurrenciesController : ApiControllerBase
{
    public const string CacheKey = "currencies:active";

    private readonly IApplicationDbContext _db;
    private readonly ICacheService _cache;

    public CurrenciesController(IApplicationDbContext db, ICacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    [HttpGet]
    public async Task<ActionResult<List<CurrencyDto>>> GetActive(CancellationToken ct)
    {
        var cached = await _cache.GetAsync<List<CurrencyDto>>(CacheKey, ct);
        if (cached != null) return cached;

        var list = await _db.CurrencyRates.AsNoTracking()
            .Where(c => c.IsActive)
            .OrderByDescending(c => c.IsBase).ThenBy(c => c.SortOrder)
            .Select(c => new CurrencyDto(c.Code, c.Symbol, c.NameUk, c.NameEn, c.RateToBase, c.IsBase))
            .ToListAsync(ct);

        await _cache.SetAsync(CacheKey, list, TimeSpan.FromMinutes(30), ct);
        return list;
    }
}
