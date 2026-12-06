namespace KYIMarketplace.Controllers.V1;

[Route("api/v1/delivery")]
public class DeliveryController : ApiControllerBase
{
    private readonly INovaPoshtaService _np;
    private readonly ICacheService _cache;
    private readonly ILogger<DeliveryController> _logger;

    public DeliveryController(INovaPoshtaService np, ICacheService cache, ILogger<DeliveryController> logger)
    {
        _np = np;
        _cache = cache;
        _logger = logger;
    }

    /// <summary>Доступні способи доставки та оплати (для сторінки оформлення замовлення).</summary>
    [HttpGet("options")]
    public ActionResult<DeliveryOptionsResponse> Options() => new DeliveryOptionsResponse(
        new List<DeliveryOptionDto>
        {
            new(nameof(DeliveryMethod.NovaPoshtaBranch), (int)DeliveryMethod.NovaPoshtaBranch, "Відділення Нової пошти", "Nova Poshta branch"),
            new(nameof(DeliveryMethod.NovaPoshtaPostomat), (int)DeliveryMethod.NovaPoshtaPostomat, "Поштомат Нової пошти", "Nova Poshta parcel locker"),
            new(nameof(DeliveryMethod.Courier), (int)DeliveryMethod.Courier, "Кур'єрська доставка", "Courier delivery"),
            new(nameof(DeliveryMethod.SelfPickup), (int)DeliveryMethod.SelfPickup, "Самовивіз", "Self pickup")
        },
        new List<DeliveryOptionDto>
        {
            new(nameof(PaymentMethod.OnlineCard), (int)PaymentMethod.OnlineCard, "Онлайн-оплата карткою", "Online card payment"),
            new(nameof(PaymentMethod.CashOnDelivery), (int)PaymentMethod.CashOnDelivery, "Післяплата", "Cash on delivery")
        });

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
