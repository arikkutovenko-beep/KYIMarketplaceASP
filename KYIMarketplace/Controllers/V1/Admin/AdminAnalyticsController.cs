namespace KYIMarketplace.Controllers.V1.Admin;

[Authorize(Roles = "Admin")]
[Route("api/v1/admin/analytics")]
public class AdminAnalyticsController : ApiControllerBase
{
    private readonly IApplicationDbContext _db;

    public AdminAnalyticsController(IApplicationDbContext db)
    {
        _db = db;
    }

    /// <summary>Базова аналітика: замовлення, дохід, популярні товари, нові користувачі (за замовчуванням - останні 30 днів).</summary>
    [HttpGet]
    public async Task<ActionResult<AnalyticsDto>> Get([FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct)
    {
        var toDate = to != null ? DateHelper.AsUtc(to.Value).Date : DateTime.UtcNow.Date;
        var fromDate = from != null ? DateHelper.AsUtc(from.Value).Date : toDate.AddDays(-29);
        if (fromDate > toDate) return Fail(400, "Початкова дата має бути не пізнішою за кінцеву.");

        var end = toDate.AddDays(1); // кінець включно

        var orders = _db.Orders.AsNoTracking().Where(o => o.CreatedAt >= fromDate && o.CreatedAt < end);
        var valid = orders.Where(o => o.Status != OrderStatus.Cancelled && o.Status != OrderStatus.Returned);

        var ordersCount = await orders.CountAsync(ct);
        var revenue = await valid.SumAsync(o => (decimal?)o.TotalAmount, ct) ?? 0m;
        var validCount = await valid.CountAsync(ct);
        var newUsers = await _db.Users.CountAsync(u => u.CreatedAt >= fromDate && u.CreatedAt < end, ct);

        var byStatus = (await orders.GroupBy(o => o.Status).Select(g => new { Status = g.Key, Count = g.Count() }).ToListAsync(ct))
            .OrderBy(x => x.Status).Select(x => new StatusCountDto(x.Status, x.Count)).ToList();

        var popular = (await _db.OrderItems.AsNoTracking()
                .Where(i => i.Order.CreatedAt >= fromDate && i.Order.CreatedAt < end
                            && i.Order.Status != OrderStatus.Cancelled && i.Order.Status != OrderStatus.Returned)
                .GroupBy(i => i.ProductVariantId)
                .Select(g => new
                {
                    VariantId = g.Key,
                    Qty = g.Sum(x => x.Quantity),
                    Revenue = g.Sum(x => x.UnitPriceSnapshot * x.Quantity),
                    Name = g.Max(x => x.ProductNameSnapshot)
                })
                .OrderByDescending(x => x.Qty).Take(10)
                .ToListAsync(ct))
            .Select(x => new PopularProductDto(x.VariantId, x.Name ?? string.Empty, x.Qty, x.Revenue)).ToList();

        var daily = (await orders.GroupBy(o => o.CreatedAt.Date)
                .Select(g => new
                {
                    Date = g.Key,
                    Count = g.Count(),
                    Revenue = g.Sum(o => o.Status != OrderStatus.Cancelled && o.Status != OrderStatus.Returned ? o.TotalAmount : 0m)
                })
                .ToListAsync(ct))
            .OrderBy(x => x.Date).Select(x => new DailyStatDto(x.Date, x.Count, x.Revenue)).ToList();

        return new AnalyticsDto(fromDate, toDate, ordersCount, revenue,
            validCount == 0 ? 0 : Math.Round(revenue / validCount, 2), newUsers, byStatus, popular, daily);
    }
}
