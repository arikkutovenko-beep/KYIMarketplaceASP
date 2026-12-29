using System.Text.Json;

namespace KYIMarketplace.Controllers.V1;

[Route("api/v1/orders")]
public class OrdersController : ApiControllerBase
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private readonly IApplicationDbContext _db;
    private readonly CartStorage _cart;
    private readonly IPaymentService _payment;
    private readonly IEmailService _email;
    private readonly ILogger<OrdersController> _logger;
    private readonly IConfiguration _cfg;

    public OrdersController(
        IApplicationDbContext db,
        CartStorage cart,
        IPaymentService payment,
        IEmailService email,
        ILogger<OrdersController> logger,
        IConfiguration cfg)
    {
        _cfg = cfg;
        _db = db;
        _cart = cart;
        _payment = payment;
        _email = email;
        _logger = logger;
    }

    private string? HeaderAnonId => CartStorage.ValidateAnonId(Request.Headers[CartStorage.HeaderName].FirstOrDefault());

    // ---------- Промокод ----------

    /// <summary>Перевірка промокоду для поточного кошика.</summary>
    [HttpPost("promo/validate")]
    public async Task<ActionResult<ValidatePromoResponse>> ValidatePromo([FromBody] ValidatePromoRequest r, CancellationToken ct)
    {
        var uid = CurrentUserId;
        var lines = await _cart.LoadAsync(uid, uid == null ? HeaderAnonId : null, ct);
        if (lines.Count == 0) return new ValidatePromoResponse(false, 0, 0, MessageTranslator.ForRequest(HttpContext, "Кошик порожній."));

        var ids = lines.Keys.ToList();
        var prices = await _db.ProductVariants.AsNoTracking()
            .Where(v => ids.Contains(v.Id) && v.Product.IsActive && v.Product.Seller.Status == SellerStatus.Approved)
            .ToDictionaryAsync(v => v.Id, v => v.Price, ct);
        var subTotal = prices.Sum(p => p.Value * lines[p.Key]);

        var code = r.Code.Trim().ToUpperInvariant();
        var promo = await _db.PromoCodes.AsNoTracking().FirstOrDefaultAsync(p => p.Code == code, ct);
        var error = PromoCodeRules.Validate(promo, subTotal, DateTime.UtcNow);
        if (error != null) return new ValidatePromoResponse(false, 0, subTotal, MessageTranslator.ForRequest(HttpContext, error));

        var discount = PromoCodeRules.Discount(promo!, subTotal);
        return new ValidatePromoResponse(true, discount, subTotal - discount, null);
    }

    // ---------- Оформлення (гість або покупець) ----------

    [HttpPost("checkout")]
    public async Task<ActionResult<CheckoutResponse>> Checkout([FromBody] CheckoutRequest r, CancellationToken ct)
    {
        if (!Enum.IsDefined(r.DeliveryMethod)) return Fail(400, "Невідомий спосіб доставки.");
        if (!Enum.IsDefined(r.PaymentMethod)) return Fail(400, "Невідомий спосіб оплати.");

        var phone = PhoneHelper.Normalize(r.Phone);
        if (phone == null) return Fail(400, "Некоректний номер телефону.", "INVALID_PHONE");

        var city = r.DeliveryCity?.Trim() ?? string.Empty;
        var address = r.DeliveryAddress?.Trim() ?? string.Empty;
        if (r.DeliveryMethod != DeliveryMethod.SelfPickup && (city.Length == 0 || address.Length == 0))
            return Fail(400, "Вкажіть місто та адресу/відділення доставки.", "DELIVERY_REQUIRED");

        var uid = CurrentUserId;
        var anon = uid == null ? HeaderAnonId : null;

        if (uid != null && await _db.Users.AnyAsync(u => u.Id == uid && u.IsBlocked, ct))
            return Fail(403, "Акаунт заблоковано.", "USER_BLOCKED");

        var lines = await _cart.LoadAsync(uid, anon, ct);
        if (lines.Count == 0) return Fail(400, "Кошик порожній.", "CART_EMPTY");

        // Товари
        var ids = lines.Keys.ToList();
        var variants = await _db.ProductVariants
            .AsNoTracking()
            .Include(v => v.Product)
            .Where(v => ids.Contains(v.Id) && v.Product.IsActive && v.Product.Seller.Status == SellerStatus.Approved)
            .ToListAsync(ct);

        if (variants.Count != lines.Count)
            return Fail(409, "Деякі товари з кошика більше недоступні. Оновіть кошик.", "ITEMS_UNAVAILABLE");

        var short_ = variants.Where(v => v.StockQuantity < lines[v.Id]).Select(v => v.Product.NameUk).ToList();
        if (short_.Count > 0)
            return Fail(409, $"Недостатньо товару в наявності: {string.Join(", ", short_)}.", "OUT_OF_STOCK");

        var subTotal = variants.Sum(v => v.Price * lines[v.Id]);

        // Промокод
        PromoCode? promo = null;
        decimal discount = 0;
        if (!string.IsNullOrWhiteSpace(r.PromoCode))
        {
            var code = r.PromoCode.Trim().ToUpperInvariant();
            promo = await _db.PromoCodes.FirstOrDefaultAsync(p => p.Code == code, ct);
            var promoError = PromoCodeRules.Validate(promo, subTotal, DateTime.UtcNow);
            if (promoError != null) return Fail(400, promoError, "INVALID_PROMO");
            discount = PromoCodeRules.Discount(promo!, subTotal);
        }

        // Доставка (безкоштовна від порогу тарифу; поріг рахується від суми після знижки)
        var shipping = await ShippingCalculator.QuoteAsync(_db, r.DeliveryMethod, subTotal - discount, ct);
        if (shipping == null) return Fail(400, "Цей спосіб доставки тимчасово недоступний.", "DELIVERY_UNAVAILABLE");

        var giftWrapCost = r.GiftWrap ? CartPricing.GiftWrapPrice(_cfg) : 0m;

        // Усе нижче - одна транзакція: склад, лічильники, замовлення і кошик змінюються разом або не змінюються зовсім.
        // Умова StockQuantity >= qty не дає продати один залишок двічі; сталий порядок рядків - щоб покупці не блокували одне одного.
        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        foreach (var (variantId, qty) in lines.OrderBy(l => l.Key))
        {
            var rows = await _db.ProductVariants
                .Where(v => v.Id == variantId && v.StockQuantity >= qty)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.StockQuantity, v => v.StockQuantity - qty), ct);

            if (rows == 0) return Fail(409, "Хтось встиг купити частину товарів. Оновіть кошик.", "OUT_OF_STOCK");
        }

        foreach (var sold in variants.GroupBy(v => v.ProductId, v => lines[v.Id]).OrderBy(g => g.Key))
        {
            var qty = sold.Sum();
            await _db.Products.Where(p => p.Id == sold.Key)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.SalesCount, p => p.SalesCount + qty), ct);
        }

        var order = new Order
        {
            OrderNumber = await GenerateOrderNumberAsync(ct),
            UserId = uid,
            CustomerFirstName = r.FirstName.Trim(),
            CustomerLastName = r.LastName.Trim(),
            CustomerPhone = phone,
            CustomerEmail = r.Email.Trim().ToLowerInvariant(),
            Status = OrderStatus.New,
            DeliveryMethod = r.DeliveryMethod,
            PaymentMethod = r.PaymentMethod,
            DeliveryCity = city,
            DeliveryAddress = address,
            SubTotal = subTotal,
            DiscountAmount = discount,
            ShippingCost = shipping.Cost,
            GiftWrap = r.GiftWrap,
            GiftWrapCost = giftWrapCost,
            CustomerNote = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim(),
            TotalAmount = subTotal - discount + shipping.Cost + giftWrapCost,
            PromoCodeId = promo?.Id
        };
        OrderTimeline.Record(_db, order, OrderStatus.New, uid);

        foreach (var v in variants)
        {
            var qty = lines[v.Id];
            var name = string.IsNullOrWhiteSpace(v.VariantNameUk) ? v.Product.NameUk : $"{v.Product.NameUk} ({v.VariantNameUk})";
            order.Items.Add(new OrderItem
            {
                ProductVariantId = v.Id,
                ProductNameSnapshot = name,
                UnitPriceSnapshot = v.Price,
                Quantity = qty,
                SellerId = v.Product.SellerId
            });
        }

        if (promo != null) promo.UsedCount++;
        _db.Orders.Add(order);

        await _db.SaveChangesAsync(ct);
        if (uid != null) await _cart.ClearAsync(uid, null, ct);
        await transaction.CommitAsync(ct);

        // кошик гостя лежить у Redis, тож очищаємо його лише після успішного збереження замовлення
        if (uid == null) await _cart.ClearAsync(null, anon, CancellationToken.None);

        string? paymentUrl = null;
        if (order.PaymentMethod == PaymentMethod.OnlineCard)
        {
            try
            {
                paymentUrl = (await _payment.CreateCheckoutAsync(order.Id, order.OrderNumber, order.TotalAmount,
                    $"Замовлення {order.OrderNumber}", ct)).PaymentUrl;
            }
            catch (Exception ex)
            {
                // замовлення вже створене - клієнт зможе повторити оплату через POST /orders/pay
                _logger.LogError(ex, "Payment checkout creation failed for order {Order}", order.OrderNumber);
            }
        }

        await _email.TrySendAsync(_logger, order.CustomerEmail, $"Замовлення {order.OrderNumber} - KYI Marketplace",
            EmailTemplates.OrderCreated(order), ct);
        await NotifySellersAsync(order, ct);

        return StatusCode(StatusCodes.Status201Created,
            new CheckoutResponse(order.Id, order.OrderNumber, order.TotalAmount, paymentUrl));
    }

    /// <summary>Повторне створення посилання на оплату (для гостя - за номером замовлення і email).</summary>
    [HttpPost("pay")]
    public async Task<ActionResult<CheckoutResponse>> Pay([FromBody] PayRequest r, CancellationToken ct)
    {
        var number = r.OrderNumber.Trim();
        var email = r.Email.Trim().ToLowerInvariant();
        var order = await _db.Orders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.OrderNumber == number && o.CustomerEmail == email, ct);

        if (order == null) return Fail(404, "Замовлення не знайдено.");
        if (order.PaymentMethod != PaymentMethod.OnlineCard || order.IsPaid || order.Status is OrderStatus.Cancelled or OrderStatus.Returned)
            return Fail(409, "Для цього замовлення оплата недоступна.");

        var result = await _payment.CreateCheckoutAsync(order.Id, order.OrderNumber, order.TotalAmount, $"Замовлення {order.OrderNumber}", ct);
        return new CheckoutResponse(order.Id, order.OrderNumber, order.TotalAmount, result.PaymentUrl);
    }

    /// <summary>Webhook платіжної системи. Очікує JSON { "transactionId": "...", "status": "success" }.</summary>
    [HttpPost("payment-webhook")]
    public async Task<IActionResult> PaymentWebhook(CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body);
        var payload = await reader.ReadToEndAsync(ct);
        var signature = Request.Headers["X-Signature"].FirstOrDefault() ?? string.Empty;

        if (!await _payment.VerifyWebhookAsync(payload, signature, ct)) return Unauthorized();

        PaymentWebhookPayload? data;
        try { data = JsonSerializer.Deserialize<PaymentWebhookPayload>(payload, JsonOpts); }
        catch (JsonException) { return BadRequest(); }

        if (data?.TransactionId == null || !data.TransactionId.StartsWith("tx_")) return BadRequest();
        if (!string.Equals(data.Status, "success", StringComparison.OrdinalIgnoreCase)) return Ok();
        if (!Guid.TryParseExact(data.TransactionId[3..], "N", out var orderId)) return BadRequest();

        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId, ct);
        if (order == null) return NotFound();
        if (order.IsPaid) return Ok();

        order.IsPaid = true;
        if (order.Status is OrderStatus.New or OrderStatus.Confirmed) OrderTimeline.SetStatus(_db, order, OrderStatus.Paid, comment: "Оплату отримано");
        await _db.SaveChangesAsync(ct);

        await _email.TrySendAsync(_logger, order.CustomerEmail, $"Замовлення {order.OrderNumber}: оплачено",
            EmailTemplates.OrderStatusChanged(order), ct);
        return Ok();
    }

    // ---------- Історія замовлень ----------

    [Authorize]
    [HttpGet]
    public async Task<ActionResult<PaginatedList<OrderDto>>> MyOrders(
        [FromQuery] OrderStatus? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 10, CancellationToken ct = default)
    {
        var (p, size) = Paging(page, pageSize, 50);
        var uid = CurrentUserId;

        var q = _db.Orders.AsNoTracking().Where(o => o.UserId == uid);
        if (status != null) q = q.Where(o => o.Status == status);

        var total = await q.CountAsync(ct);
        var orders = await q.OrderByDescending(o => o.CreatedAt)
            .Skip((p - 1) * size).Take(size)
            .Include(o => o.Items).Include(o => o.PromoCode)
            .AsSplitQuery()
            .ToListAsync(ct);

        var dtos = await OrderMapper.MapAsync(_db, orders, ct);
        return new PaginatedList<OrderDto>(dtos, total, p, size);
    }

    [Authorize]
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<OrderDto>> GetMyOrder(Guid id, CancellationToken ct)
    {
        var uid = CurrentUserId;
        var order = await _db.Orders.AsNoTracking()
            .Include(o => o.Items).Include(o => o.PromoCode)
            .FirstOrDefaultAsync(o => o.Id == id && o.UserId == uid, ct);
        if (order == null) return Fail(404, "Замовлення не знайдено.");

        return (await OrderMapper.MapAsync(_db, new[] { order }, ct))[0];
    }

    /// <summary>Відстеження замовлення гостем: номер замовлення + email.</summary>
    [HttpGet("track")]
    public async Task<ActionResult<OrderDto>> Track([FromQuery] string orderNumber, [FromQuery] string email, CancellationToken ct)
    {
        var number = (orderNumber ?? string.Empty).Trim();
        var mail = (email ?? string.Empty).Trim().ToLowerInvariant();

        var order = await _db.Orders.AsNoTracking()
            .Include(o => o.Items).Include(o => o.PromoCode)
            .FirstOrDefaultAsync(o => o.OrderNumber == number && o.CustomerEmail == mail, ct);
        if (order == null) return Fail(404, "Замовлення не знайдено.");

        return (await OrderMapper.MapAsync(_db, new[] { order }, ct))[0];
    }

    [Authorize]
    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<OrderDto>> Cancel(Guid id, CancellationToken ct)
    {
        var uid = CurrentUserId;
        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        await OrderStockHelper.LockAsync(_db, id, ct);
        var order = await _db.Orders.Include(o => o.Items).Include(o => o.PromoCode)
            .FirstOrDefaultAsync(o => o.Id == id && o.UserId == uid, ct);
        if (order == null) return Fail(404, "Замовлення не знайдено.");

        if (order.Status is not (OrderStatus.New or OrderStatus.Confirmed))
            return Fail(409, "Це замовлення вже не можна скасувати.", "CANNOT_CANCEL");
        if (order.IsPaid)
            return Fail(409, "Замовлення оплачено - для скасування зверніться до підтримки.", "ALREADY_PAID");
        if (order.Items.Any(i => i.FulfillmentStatus == FulfillmentStatus.Shipped))
            return Fail(409, "Частину замовлення вже відправлено - скасування неможливе.", "ALREADY_SHIPPED");

        OrderTimeline.SetStatus(_db, order, OrderStatus.Cancelled, uid, "Скасовано покупцем");
        foreach (var item in order.Items) item.FulfillmentStatus = FulfillmentStatus.Cancelled;
        await _db.SaveChangesAsync(ct);
        await OrderStockHelper.RestoreStockAsync(_db, order, ct);
        await transaction.CommitAsync(ct);

        await _email.TrySendAsync(_logger, order.CustomerEmail, $"Замовлення {order.OrderNumber}: скасовано",
            EmailTemplates.OrderStatusChanged(order), ct);

        return (await OrderMapper.MapAsync(_db, new[] { order }, ct))[0];
    }

    // ---------- helpers ----------

    /// <summary>Лист кожному продавцю, чиї товари є в замовленні (лише його позиції).</summary>
    private async Task NotifySellersAsync(Order order, CancellationToken ct)
    {
        var sellerIds = order.Items.Select(i => i.SellerId).Distinct().ToList();
        var sellers = await _db.Sellers.AsNoTracking()
            .Where(s => sellerIds.Contains(s.Id) && s.User != null)
            .Select(s => new { s.Id, s.Name, Email = s.User!.Email })
            .ToListAsync(ct);

        var link = $"{FrontendUrl(_cfg)}/seller/orders/{order.Id}";
        foreach (var s in sellers)
        {
            await _email.TrySendAsync(_logger, s.Email, $"Нове замовлення {order.OrderNumber} - KYI Marketplace",
                EmailTemplates.SellerNewOrder(s.Name, order, order.Items.Where(i => i.SellerId == s.Id), link), ct);
        }
    }

    private sealed class PaymentWebhookPayload
    {
        public string? TransactionId { get; set; }
        public string? Status { get; set; }
    }

    private async Task<string> GenerateOrderNumberAsync(CancellationToken ct)
    {
        for (var i = 0; i < 10; i++)
        {
            var number = $"KYI-{DateTime.UtcNow:yyMMdd}-{Random.Shared.Next(100000, 999999)}";
            if (!await _db.Orders.IgnoreQueryFilters().AnyAsync(o => o.OrderNumber == number, ct)) return number;
        }

        return $"KYI-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    }
}
