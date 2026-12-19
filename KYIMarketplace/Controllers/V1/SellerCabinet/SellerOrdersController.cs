namespace KYIMarketplace.Controllers.V1.SellerCabinet;

/// <summary>
/// Замовлення в кабінеті продавця. Продавець бачить лише замовлення, що містять його товари,
/// і лише свої позиції в них; комплектує та відправляє свою частину (ТТН).
/// </summary>
[RequireApprovedSeller]
[Route("api/v1/seller/orders")]
public class SellerOrdersController : SellerControllerBase
{
    private readonly IEmailService _email;
    private readonly ILogger<SellerOrdersController> _logger;

    public SellerOrdersController(IApplicationDbContext db, IEmailService email, ILogger<SellerOrdersController> logger)
        : base(db)
    {
        _email = email;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<PaginatedList<SellerOrderDto>>> List([FromQuery] SellerOrderQuery f, CancellationToken ct)
    {
        var sellerId = await CurrentSellerIdAsync(ct);
        if (sellerId == null) return SellerNotFound();
        var sid = sellerId.Value;
        var (page, size) = Paging(f.Page, f.PageSize);

        var q = Db.Orders.AsNoTracking().Where(o => o.Items.Any(i => i.SellerId == sid));

        if (f.Status != null) q = q.Where(o => o.Status == f.Status);
        if (f.From != null)
        {
            var from = DateHelper.AsUtc(f.From.Value);
            q = q.Where(o => o.CreatedAt >= from);
        }

        if (f.To != null)
        {
            var to = DateHelper.AsUtc(f.To.Value).Date.AddDays(1);
            q = q.Where(o => o.CreatedAt < to);
        }

        // стан "моєї частини" замовлення - найменш просунутий серед моїх нескасованих позицій
        q = f.Fulfillment switch
        {
            FulfillmentStatus.New => q.Where(o => o.Items.Any(i => i.SellerId == sid && i.FulfillmentStatus == FulfillmentStatus.New)),
            FulfillmentStatus.Processing => q.Where(o =>
                !o.Items.Any(i => i.SellerId == sid && i.FulfillmentStatus == FulfillmentStatus.New) &&
                o.Items.Any(i => i.SellerId == sid && i.FulfillmentStatus == FulfillmentStatus.Processing)),
            FulfillmentStatus.Shipped => q.Where(o =>
                o.Items.Any(i => i.SellerId == sid && i.FulfillmentStatus == FulfillmentStatus.Shipped) &&
                !o.Items.Any(i => i.SellerId == sid && (i.FulfillmentStatus == FulfillmentStatus.New || i.FulfillmentStatus == FulfillmentStatus.Processing))),
            FulfillmentStatus.Cancelled => q.Where(o => o.Items.Where(i => i.SellerId == sid).All(i => i.FulfillmentStatus == FulfillmentStatus.Cancelled)),
            _ => q
        };

        foreach (var term in SearchHelper.Tokenize(f.Search, 3))
        {
            var pattern = $"%{SearchHelper.EscapeLike(term)}%";
            q = q.Where(o => EF.Functions.ILike(o.OrderNumber, pattern) || EF.Functions.ILike(o.CustomerLastName, pattern)
                             || EF.Functions.ILike(o.CustomerPhone, pattern) || EF.Functions.ILike(o.CustomerEmail, pattern));
        }

        var total = await q.CountAsync(ct);
        var orders = await q.OrderByDescending(o => o.CreatedAt)
            .Skip((page - 1) * size).Take(size)
            .Include(o => o.Items.Where(i => i.SellerId == sid))
            .AsSplitQuery()
            .ToListAsync(ct);

        return new PaginatedList<SellerOrderDto>(await MapAsync(orders, ct), total, page, size);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SellerOrderDto>> Get(Guid id, CancellationToken ct)
    {
        var sellerId = await CurrentSellerIdAsync(ct);
        if (sellerId == null) return SellerNotFound();

        var order = await LoadAsync(id, sellerId.Value, tracked: false, ct);
        if (order == null) return Fail(404, "Замовлення не знайдено.");
        return (await MapAsync(new List<Order> { order }, ct))[0];
    }

    /// <summary>
    /// Зміна стану своєї частини замовлення: Processing (комплектується) або Shipped (відправлено, потрібна ТТН).
    /// Коли всі продавці відправили свої частини - замовлення автоматично переходить у статус "Відправлено".
    /// </summary>
    [HttpPut("{id:guid}/fulfillment")]
    public async Task<ActionResult<SellerOrderDto>> UpdateFulfillment(Guid id, [FromBody] UpdateFulfillmentRequest r, CancellationToken ct)
    {
        if (r.Status is not (FulfillmentStatus.Processing or FulfillmentStatus.Shipped))
            return Fail(400, "Продавець може встановити лише статус Processing або Shipped.");

        var sellerId = await CurrentSellerIdAsync(ct);
        if (sellerId == null) return SellerNotFound();
        var sid = sellerId.Value;

        // потрібні всі позиції замовлення - щоб визначити, чи відправлено його повністю
        var order = await Db.Orders.Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == id && o.Items.Any(i => i.SellerId == sid), ct);
        if (order == null) return Fail(404, "Замовлення не знайдено.");

        if (order.Status is not (OrderStatus.New or OrderStatus.Confirmed or OrderStatus.Paid))
            return Fail(409, "Стан цього замовлення вже не можна змінити.", "ORDER_CLOSED");

        var mine = order.Items.Where(i => i.SellerId == sid && i.FulfillmentStatus != FulfillmentStatus.Cancelled).ToList();
        if (mine.Count == 0) return Fail(409, "Ваші позиції в цьому замовленні скасовано.", "ITEMS_CANCELLED");
        if (mine.Any(i => i.FulfillmentStatus >= r.Status))
            return Fail(409, "Частина позицій уже в цьому або пізнішому стані.", "INVALID_TRANSITION");

        string? tracking = null;
        if (r.Status == FulfillmentStatus.Shipped)
        {
            if (order.PaymentMethod == PaymentMethod.OnlineCard && !order.IsPaid)
                return Fail(409, "Замовлення ще не оплачено - відправка неможлива.", "NOT_PAID");

            tracking = string.IsNullOrWhiteSpace(r.TrackingNumber) ? null : r.TrackingNumber.Trim();
            if (tracking == null && order.DeliveryMethod != DeliveryMethod.SelfPickup)
                return Fail(400, "Вкажіть номер ТТН відправлення.", "TRACKING_REQUIRED");
        }

        foreach (var item in mine)
        {
            item.FulfillmentStatus = r.Status;
            if (tracking != null) item.TrackingNumber = tracking;
        }

        var previous = order.Status;
        if (order.Status == OrderStatus.New) OrderTimeline.SetStatus(Db, order, OrderStatus.Confirmed, CurrentUserId, "Продавець прийняв замовлення в роботу");

        var active = order.Items.Where(i => i.FulfillmentStatus != FulfillmentStatus.Cancelled).ToList();
        if (active.All(i => i.FulfillmentStatus == FulfillmentStatus.Shipped))
        {
            OrderTimeline.SetStatus(Db, order, OrderStatus.Shipped, CurrentUserId);
            var numbers = active.Select(i => i.TrackingNumber).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().ToList();
            if (numbers.Count > 0)
            {
                var joined = string.Join(", ", numbers);
                order.TrackingNumber = joined.Length > 100 ? joined[..100] : joined;
            }
        }

        await Db.SaveChangesAsync(ct);

        if (order.Status != previous)
        {
            await _email.TrySendAsync(_logger, order.CustomerEmail,
                $"Замовлення {order.OrderNumber}: {EmailTemplates.StatusLabel(order.Status)}",
                EmailTemplates.OrderStatusChanged(order), ct);
        }

        var reloaded = await LoadAsync(id, sid, tracked: false, ct);
        return (await MapAsync(new List<Order> { reloaded! }, ct))[0];
    }

    // ---------- helpers ----------

    private Task<Order?> LoadAsync(Guid id, Guid sid, bool tracked, CancellationToken ct)
    {
        var q = Db.Orders.Include(o => o.Items.Where(i => i.SellerId == sid)).Where(o => o.Id == id && o.Items.Any(i => i.SellerId == sid));
        if (!tracked) q = q.AsNoTracking();
        return q.FirstOrDefaultAsync(ct);
    }

    /// <summary>Замовлення мають бути завантажені лише з позиціями поточного продавця.</summary>
    private async Task<List<SellerOrderDto>> MapAsync(List<Order> orders, CancellationToken ct)
    {
        var variantIds = orders.SelectMany(o => o.Items).Select(i => i.ProductVariantId).Distinct().ToList();
        var info = (await Db.ProductVariants.IgnoreQueryFilters().AsNoTracking()
                .Where(v => variantIds.Contains(v.Id))
                .Select(v => new
                {
                    v.Id,
                    v.Product.Slug,
                    Image = v.Images.OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault()
                })
                .ToListAsync(ct))
            .ToDictionary(x => x.Id);

        return orders.Select(o =>
        {
            var items = o.Items.OrderBy(i => i.CreatedAt).Select(i =>
            {
                info.TryGetValue(i.ProductVariantId, out var x);
                return new SellerOrderItemDto(i.Id, i.ProductVariantId, i.ProductNameSnapshot, i.UnitPriceSnapshot, i.Quantity,
                    i.UnitPriceSnapshot * i.Quantity, x?.Image, x?.Slug, i.FulfillmentStatus, i.TrackingNumber);
            }).ToList();

            var active = items.Where(i => i.FulfillmentStatus != FulfillmentStatus.Cancelled).ToList();
            var fulfillment = active.Count == 0 ? FulfillmentStatus.Cancelled : active.Min(i => i.FulfillmentStatus);

            return new SellerOrderDto(o.Id, o.OrderNumber, o.CreatedAt, o.Status, fulfillment, o.IsPaid, o.PaymentMethod,
                o.DeliveryMethod, o.DeliveryCity, o.DeliveryAddress, $"{o.CustomerFirstName} {o.CustomerLastName}".Trim(),
                o.CustomerPhone, o.CustomerEmail, items.Sum(i => i.Quantity), active.Sum(i => i.LineTotal), items,
                o.GiftWrap, o.CustomerNote);
        }).ToList();
    }
}
