namespace KYIMarketplace.Controllers.V1.Admin;

/// <summary>Налаштування курсів валют (фіксований курс, встановлюється адміністратором).</summary>
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/currencies")]
public class AdminCurrenciesController : ApiControllerBase
{
    private readonly IApplicationDbContext _db;
    private readonly ICacheService _cache;

    public AdminCurrenciesController(IApplicationDbContext db, ICacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    [HttpGet]
    public async Task<ActionResult<List<CurrencyDto>>> GetAll(CancellationToken ct) =>
        await _db.CurrencyRates.AsNoTracking()
            .OrderByDescending(c => c.IsBase).ThenBy(c => c.SortOrder)
            .Select(c => new CurrencyDto(c.Code, c.Symbol, c.NameUk, c.NameEn, c.RateToBase, c.IsBase))
            .ToListAsync(ct);

    [HttpPut("{code}")]
    public async Task<ActionResult<CurrencyDto>> Update(string code, [FromBody] UpdateCurrencyRequest r, CancellationToken ct)
    {
        var normalized = code.Trim().ToUpperInvariant();
        var currency = await _db.CurrencyRates.FirstOrDefaultAsync(c => c.Code == normalized, ct);
        if (currency == null) return Fail(404, "Валюту не знайдено.");

        if (currency.IsBase)
        {
            if (r.RateToBase != 1m) return Fail(400, "Курс базової валюти завжди дорівнює 1.", "BASE_CURRENCY");
            if (r.IsActive == false) return Fail(400, "Базову валюту не можна вимкнути.", "BASE_CURRENCY");
        }

        currency.RateToBase = r.RateToBase;
        if (!string.IsNullOrWhiteSpace(r.Symbol)) currency.Symbol = r.Symbol.Trim();
        if (r.IsActive != null) currency.IsActive = r.IsActive.Value;

        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync(CurrenciesController.CacheKey, ct);

        return new CurrencyDto(currency.Code, currency.Symbol, currency.NameUk, currency.NameEn, currency.RateToBase, currency.IsBase);
    }
}
