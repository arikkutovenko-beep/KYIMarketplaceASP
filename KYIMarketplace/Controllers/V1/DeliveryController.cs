namespace KYIMarketplace.Controllers.V1;

[Route("api/v1/delivery")]
public class DeliveryController : ApiControllerBase
{
    private readonly INovaPoshtaService _np;
    private readonly ICacheService _cache;
    private readonly ILogger<DeliveryController> _logger;
    private readonly IApplicationDbContext _db;

    public DeliveryController(INovaPoshtaService np, ICacheService cache, ILogger<DeliveryController> logger, IApplicationDbContext db)
    {
        _db = db;
        _np = np;
        _cache = cache;
        _logger = logger;
    }

    public const string TariffsCacheKey = "delivery:tariffs";

    private static readonly (DeliveryMethod Method, string Uk, string En)[] DeliveryNames =
    {
        (DeliveryMethod.NovaPoshtaBranch, "Відділення Нової пошти", "Nova Poshta branch"),
        (DeliveryMethod.NovaPoshtaPostomat, "Поштомат Нової пошти", "Nova Poshta parcel locker"),
        (DeliveryMethod.Courier, "Кур'єрська доставка", "Courier delivery"),
        (DeliveryMethod.SelfPickup, "Самовивіз", "Self pickup")
    };

    /// <summary>Доступні способи доставки (з ціною та порогом безкоштовної доставки) та оплати - для сторінки оформлення замовлення.</summary>
    [HttpGet("options")]
    public async Task<ActionResult<DeliveryOptionsResponse>> Options(CancellationToken ct)
    {
        var tariffs = (await GetTariffsAsync(ct)).ToDictionary(t => t.DeliveryMethod);

        var delivery = DeliveryNames
            .Where(d => !tariffs.TryGetValue(d.Method, out var t) || t.IsActive)
            .Select(d =>
            {
                tariffs.TryGetValue(d.Method, out var t);
                return new DeliveryOptionDto(d.Method.ToString(), (int)d.Method, d.Uk, d.En,
                    t?.Price ?? 0m, t?.FreeFrom, t?.EstimatedDaysUk, t?.EstimatedDaysEn);
            })
            .ToList();

        return new DeliveryOptionsResponse(delivery, new List<DeliveryOptionDto>
        {
            new(nameof(PaymentMethod.OnlineCard), (int)PaymentMethod.OnlineCard, "Онлайн-оплата карткою", "Online card payment"),
            new(nameof(PaymentMethod.CashOnDelivery), (int)PaymentMethod.CashOnDelivery, "Післяплата", "Cash on delivery")
        });
    }

    /// <summary>Таблиця тарифів доставки (сторінка "Доставка й оплата").</summary>
    [HttpGet("tariffs")]
    public async Task<ActionResult<List<DeliveryTariffDto>>> Tariffs(CancellationToken ct) =>
        (await GetTariffsAsync(ct)).Where(t => t.IsActive).ToList();

    /// <summary>
    /// Розрахунок доставки для суми кошика (після знижки за промокодом): вартість для кожного способу
    /// та скільки залишилось до безкоштовної доставки (плашка "до безкоштовної доставки ще N").
    /// </summary>
    [HttpGet("quote")]
    public async Task<ActionResult<List<ShippingQuoteDto>>> Quote([FromQuery] decimal amount, CancellationToken ct)
    {
        if (amount < 0) return Fail(400, "Сума не може бути від'ємною.");

        var tariffs = await _db.DeliveryTariffs.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.DeliveryMethod).ToListAsync(ct);
        return tariffs.Select(t => ShippingCalculator.Quote(t, amount)).ToList();
    }

    private async Task<List<DeliveryTariffDto>> GetTariffsAsync(CancellationToken ct)
    {
        var cached = await _cache.GetAsync<List<DeliveryTariffDto>>(TariffsCacheKey, ct);
        if (cached != null) return cached;

        var list = await _db.DeliveryTariffs.AsNoTracking().OrderBy(t => t.DeliveryMethod)
            .Select(t => new DeliveryTariffDto(t.DeliveryMethod, t.Price, t.FreeFrom, t.EstimatedDaysUk, t.EstimatedDaysEn, t.IsActive))
            .ToListAsync(ct);
        await _cache.SetAsync(TariffsCacheKey, list, TimeSpan.FromMinutes(30), ct);
        return list;
    }

    [HttpGet("np/cities")]
    public async Task<ActionResult<IReadOnlyList<NovaPoshtaCityDto>>> Cities([FromQuery] string? q, CancellationToken ct)
    {
        var text = (q ?? string.Empty).Trim();
        if (text.Length < 2) return new List<NovaPoshtaCityDto>();

        var key = $"np:cities:{text.ToLowerInvariant()}";
        var cached = await _cache.GetAsync<List<NovaPoshtaCityDto>>(key, ct);
        if (cached != null) return cached;

        try
        {
            var result = (await _np.SearchCitiesAsync(text, ct)).ToList();
            await _cache.SetAsync(key, result, TimeSpan.FromHours(12), ct);
            return result;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Nova Poshta cities request failed");
            return Fail(502, "Сервіс Нової пошти тимчасово недоступний.");
        }
    }

    /// <param name="type">branch | postomat (визначається за описом відділення) | без значення - усі</param>
    [HttpGet("np/warehouses")]
    public async Task<ActionResult<IReadOnlyList<NovaPoshtaWarehouseDto>>> Warehouses(
        [FromQuery] string cityRef, [FromQuery] string? q, [FromQuery] string? type, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(cityRef)) return Fail(400, "Вкажіть cityRef.");

        var query = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
        var key = $"np:wh:{cityRef}:{query?.ToLowerInvariant()}";
        var cached = await _cache.GetAsync<List<NovaPoshtaWarehouseDto>>(key, ct);

        if (cached == null)
        {
            try
            {
                cached = (await _np.GetWarehousesAsync(cityRef, query, ct)).ToList();
                await _cache.SetAsync(key, cached, TimeSpan.FromHours(6), ct);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Nova Poshta warehouses request failed");
                return Fail(502, "Сервіс Нової пошти тимчасово недоступний.");
            }
        }

        static bool IsPostomat(NovaPoshtaWarehouseDto w) =>
            w.Description.Contains("Поштомат", StringComparison.OrdinalIgnoreCase)
            || w.Description.Contains("Postomat", StringComparison.OrdinalIgnoreCase);

        return type?.ToLowerInvariant() switch
        {
            "postomat" => cached.Where(IsPostomat).ToList(),
            "branch" => cached.Where(w => !IsPostomat(w)).ToList(),
            _ => cached
        };
    }
}
