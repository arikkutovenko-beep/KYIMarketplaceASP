namespace KYIMarketplace.Controllers.V1.Admin;

/// <summary>Керування тарифами доставки: ціна, поріг безкоштовної доставки, термін, увімкнення способу.</summary>
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/delivery-tariffs")]
public class AdminDeliveryTariffsController : ApiControllerBase
{
    private readonly IApplicationDbContext _db;
    private readonly ICacheService _cache;

    public AdminDeliveryTariffsController(IApplicationDbContext db, ICacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    [HttpGet]
    public async Task<ActionResult<List<DeliveryTariffDto>>> List(CancellationToken ct) =>
        await _db.DeliveryTariffs.AsNoTracking().OrderBy(t => t.DeliveryMethod)
            .Select(t => new DeliveryTariffDto(t.DeliveryMethod, t.Price, t.FreeFrom, t.EstimatedDaysUk, t.EstimatedDaysEn, t.IsActive))
            .ToListAsync(ct);

    /// <summary>Створює або оновлює тариф способу доставки.</summary>
    [HttpPut("{method}")]
    public async Task<ActionResult<DeliveryTariffDto>> Upsert(DeliveryMethod method, [FromBody] DeliveryTariffRequest r, CancellationToken ct)
    {
        if (!Enum.IsDefined(method)) return Fail(400, "Невідомий спосіб доставки.");

        if (!r.IsActive)
        {
            // спосіб без тарифу вважається доступним (безкоштовним)
            var states = await _db.DeliveryTariffs.AsNoTracking().ToDictionaryAsync(t => t.DeliveryMethod, t => t.IsActive, ct);
            var anyOtherActive = Enum.GetValues<DeliveryMethod>().Any(m => m != method && states.GetValueOrDefault(m, true));
            if (!anyOtherActive)
                return Fail(409, "Має залишитися хоча б один доступний спосіб доставки.", "LAST_DELIVERY_METHOD");
        }

        var tariff = await _db.DeliveryTariffs.FirstOrDefaultAsync(t => t.DeliveryMethod == method, ct);
        if (tariff == null)
        {
            tariff = new DeliveryTariff { DeliveryMethod = method };
            _db.DeliveryTariffs.Add(tariff);
        }

        tariff.Price = r.Price;
        tariff.FreeFrom = r.FreeFrom;
        tariff.EstimatedDaysUk = r.EstimatedDaysUk?.Trim() ?? string.Empty;
        tariff.EstimatedDaysEn = string.IsNullOrWhiteSpace(r.EstimatedDaysEn) ? tariff.EstimatedDaysUk : r.EstimatedDaysEn.Trim();
        tariff.IsActive = r.IsActive;

        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync(DeliveryController.TariffsCacheKey, ct);
        await ProductCache.BumpAsync(_cache, ct); // фільтр "безкоштовна доставка" залежить від порогів

        return new DeliveryTariffDto(tariff.DeliveryMethod, tariff.Price, tariff.FreeFrom, tariff.EstimatedDaysUk, tariff.EstimatedDaysEn, tariff.IsActive);
    }
}
