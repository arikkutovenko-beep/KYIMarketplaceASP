namespace KYIMarketplace.Controllers.V1.Admin;

[Authorize(Roles = "Admin")]
[Route("api/v1/admin/orders")]
public class AdminOrdersController : ApiControllerBase
{
    // дозволені переходи між статусами
    private static readonly Dictionary<OrderStatus, OrderStatus[]> Transitions = new()
    {
        [OrderStatus.New] = new[] { OrderStatus.Confirmed, OrderStatus.Paid, OrderStatus.Cancelled },
        [OrderStatus.Confirmed] = new[] { OrderStatus.Paid, OrderStatus.Shipped, OrderStatus.Cancelled },
        [OrderStatus.Paid] = new[] { OrderStatus.Shipped, OrderStatus.Cancelled },
        [OrderStatus.Shipped] = new[] { OrderStatus.Delivered, OrderStatus.Returned },
        [OrderStatus.Delivered] = new[] { OrderStatus.Returned },
        [OrderStatus.Cancelled] = Array.Empty<OrderStatus>(),
        [OrderStatus.Returned] = Array.Empty<OrderStatus>()
    };

    private readonly IApplicationDbContext _db;
    private readonly IEmailService _email;
    private readonly ILogger<AdminOrdersController> _logger;

    public AdminOrdersController(IApplicationDbContext db, IEmailService email, ILogger<AdminOrdersController> logger)
    {
        _db = db;
        _email = email;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<PaginatedList<AdminOrderListItemDto>>> List([FromQuery] AdminOrderQuery f, CancellationToken ct)
    {
        var (page, size) = Paging(f.Page, f.PageSize);
        var q = _db.Orders.AsNoTracking().AsQueryable();

        if (f.Status != null) q = q.Where(o => o.Status == f.Status);
        if (f.IsPaid != null) q = q.Where(o => o.IsPaid == f.IsPaid);
        if (f.SellerId != null) q = q.Where(o => o.Items.Any(i => i.SellerId == f.SellerId));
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

        foreach (var term in SearchHelper.Tokenize(f.Search, 3))
        {
            var pattern = $"%{SearchHelper.EscapeLike(term)}%";
            q = q.Where(o => EF.Functions.ILike(o.OrderNumber, pattern) || EF.Functions.ILike(o.CustomerEmail, pattern)
                             || EF.Functions.ILike(o.CustomerPhone, pattern) || EF.Functions.ILike(o.CustomerLastName, pattern)
                             || EF.Functions.ILike(o.CustomerFirstName, pattern));
        }

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(o => o.CreatedAt).Skip((page - 1) * size).Take(size)
            .Select(o => new
            {
                o.Id, o.OrderNumber, o.CreatedAt, o.Status, o.CustomerFirstName, o.CustomerLastName, o.CustomerPhone,
                o.CustomerEmail, o.TotalAmount, o.IsPaid, o.PaymentMethod, o.DeliveryMethod,
                ItemsCount = o.Items.Sum(i => i.Quantity)
            })
            .ToListAsync(ct);

        var items = rows.Select(o => new AdminOrderListItemDto(o.Id, o.OrderNumber, o.CreatedAt, o.Status,
            $"{o.CustomerFirstName} {o.CustomerLastName}".Trim(), o.CustomerPhone, o.CustomerEmail, o.TotalAmount,
            o.IsPaid, o.PaymentMethod, o.DeliveryMethod, o.ItemsCount)).ToList();

        return new PaginatedList<AdminOrderListItemDto>(items, total, page, size);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<OrderDto>> Get(Guid id, CancellationToken ct)
    {
        var order = await _db.Orders.AsNoTracking().Include(o => o.Items).Include(o => o.PromoCode)
            .FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order == null) return Fail(404, "Замовлення не знайдено.");

        return (await OrderMapper.MapAsync(_db, new[] { order }, ct))[0];
    }

    [HttpPut("{id:guid}/status")]
    public async Task<ActionResult<OrderDto>> UpdateStatus(Guid id, [FromBody] UpdateOrderStatusRequest r, CancellationToken ct)
    {
        if (!Enum.IsDefined(r.Status)) return Fail(400, "Невідомий статус.");

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        await OrderStockHelper.LockAsync(_db, id, ct);
        var order = await _db.Orders.Include(o => o.Items).Include(o => o.PromoCode).FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order == null) return Fail(404, "Замовлення не знайдено.");

        var changed = r.Status != order.Status;
        if (changed)
        {
            if (!Transitions[order.Status].Contains(r.Status))
                return Fail(409, $"Перехід зі статусу {order.Status} у {r.Status} неможливий.", "INVALID_TRANSITION");

            OrderTimeline.SetStatus(_db, order, r.Status, CurrentUserId, r.Comment);
            if (r.Status == OrderStatus.Paid) order.IsPaid = true;

            // синхронізуємо стан позицій продавців зі статусом замовлення
            foreach (var item in order.Items)
            {
                if (r.Status == OrderStatus.Cancelled) item.FulfillmentStatus = FulfillmentStatus.Cancelled;
                else if (r.Status is OrderStatus.Shipped or OrderStatus.Delivered && item.FulfillmentStatus != FulfillmentStatus.Cancelled)
                    item.FulfillmentStatus = FulfillmentStatus.Shipped;
            }
            if (r.Status == OrderStatus.Delivered && order.PaymentMethod == PaymentMethod.CashOnDelivery) order.IsPaid = true;
        }

        if (!string.IsNullOrWhiteSpace(r.TrackingNumber)) order.TrackingNumber = r.TrackingNumber.Trim();
        await _db.SaveChangesAsync(ct);
        if (changed && r.Status is (OrderStatus.Cancelled or OrderStatus.Returned)) await OrderStockHelper.RestoreStockAsync(_db, order, ct);
        await transaction.CommitAsync(ct);

        if (changed)
        {
            await _email.TrySendAsync(_logger, order.CustomerEmail, $"Замовлення {order.OrderNumber}: {EmailTemplates.StatusLabel(order.Status)}",
                EmailTemplates.OrderStatusChanged(order), ct);
        }

        return (await OrderMapper.MapAsync(_db, new[] { order }, ct))[0];
    }
}
