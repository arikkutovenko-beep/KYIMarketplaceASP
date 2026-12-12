namespace KYIMarketplace.Controllers.V1.SellerCabinet;

/// <summary>Аналітика продавця: продажі, дохід, топ товарів, залишки, рейтинг (за замовчуванням - останні 30 днів).</summary>
[Route("api/v1/seller/analytics")]
public class SellerAnalyticsController : SellerControllerBase
{
    private const int LowStockThreshold = 5;

    public SellerAnalyticsController(IApplicationDbContext db) : base(db)
    {
    }

    [HttpGet]
    public async Task<ActionResult<SellerAnalyticsDto>> Get([FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct)
    {
        var sellerId = await CurrentSellerIdAsync(ct);
        if (sellerId == null) return SellerNotFound();
        var sid = sellerId.Value;

        var toDate = to != null ? DateHelper.AsUtc(to.Value).Date : DateTime.UtcNow.Date;
        var fromDate = from != null ? DateHelper.AsUtc(from.Value).Date : toDate.AddDays(-29);
        if (fromDate > toDate) return Fail(400, "Початкова дата має бути не пізнішою за кінцеву.");
        var end = toDate.AddDays(1);

        // IgnoreQueryFilters - видалені пізніше товари мають лишатися в статистиці продажів
        var items = Db.OrderItems.IgnoreQueryFilters().AsNoTracking()
            .Where(i => i.SellerId == sid && i.Order.CreatedAt >= fromDate && i.Order.CreatedAt < end);
        var sold = items.Where(i => i.Order.Status != OrderStatus.Cancelled && i.Order.Status != OrderStatus.Returned
                                    && i.FulfillmentStatus != FulfillmentStatus.Cancelled);

        var ordersCount = await sold.Select(i => i.OrderId).Distinct().CountAsync(ct);
        var itemsSold = await sold.SumAsync(i => (int?)i.Quantity, ct) ?? 0;
        var revenue = await sold.SumAsync(i => (decimal?)(i.UnitPriceSnapshot * i.Quantity), ct) ?? 0m;
        var cancelled = await items
            .Where(i => i.Order.Status == OrderStatus.Cancelled || i.Order.Status == OrderStatus.Returned)
            .Select(i => i.OrderId).Distinct().CountAsync(ct);

        var byFulfillment = (await items.GroupBy(i => i.FulfillmentStatus)
                .Select(g => new { Status = g.Key, Count = g.Count() }).ToListAsync(ct))
            .OrderBy(x => x.Status).Select(x => new FulfillmentCountDto(x.Status, x.Count)).ToList();

        var top = await sold.GroupBy(i => i.ProductVariant.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                Qty = g.Sum(x => x.Quantity),
                Revenue = g.Sum(x => x.UnitPriceSnapshot * x.Quantity)
            })
            .OrderByDescending(x => x.Qty).Take(10)
            .ToListAsync(ct);

        var topIds = top.Select(t => t.ProductId).ToList();
        var products = await Db.Products.IgnoreQueryFilters().AsNoTracking()
            .Where(p => topIds.Contains(p.Id))
            .Select(p => new
            {
                p.Id,
                p.NameUk,
                Image = p.Variants.SelectMany(v => v.Images).OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault()
            })
            .ToDictionaryAsync(p => p.Id, ct);

        var topProducts = top.Select(t =>
        {
            products.TryGetValue(t.ProductId, out var p);
            return new SellerTopProductDto(t.ProductId, p?.NameUk ?? "—", p?.Image, t.Qty, t.Revenue);
        }).ToList();

        var daily = (await sold.GroupBy(i => i.Order.CreatedAt.Date)
                .Select(g => new
                {
                    Date = g.Key,
                    Orders = g.Select(x => x.OrderId).Distinct().Count(),
                    Revenue = g.Sum(x => x.UnitPriceSnapshot * x.Quantity)
                })
                .ToListAsync(ct))
            .OrderBy(x => x.Date).Select(x => new DailyStatDto(x.Date, x.Orders, x.Revenue)).ToList();

        var lowStock = await Db.ProductVariants.AsNoTracking()
            .Where(v => v.Product.SellerId == sid && v.Product.IsActive && v.StockQuantity <= LowStockThreshold)
            .OrderBy(v => v.StockQuantity).ThenBy(v => v.Product.NameUk)
            .Take(20)
            .Select(v => new SellerLowStockDto(v.ProductId, v.Id,
                v.VariantNameUk == "" ? v.Product.NameUk : v.Product.NameUk + " (" + v.VariantNameUk + ")",
                v.Sku, v.StockQuantity))
            .ToListAsync(ct);

        var productsCount = await Db.Products.CountAsync(p => p.SellerId == sid, ct);
        var activeCount = await Db.Products.CountAsync(p => p.SellerId == sid && p.IsActive, ct);
        var reviewsCount = await Db.Reviews.CountAsync(r => r.Product.SellerId == sid && r.Status == ModerationStatus.Approved, ct);
        var rating = await Db.Sellers.Where(s => s.Id == sid).Select(s => s.Rating).FirstAsync(ct);

        return new SellerAnalyticsDto(fromDate, toDate, ordersCount, itemsSold, revenue,
            ordersCount == 0 ? 0 : Math.Round(revenue / ordersCount, 2), cancelled,
            productsCount, activeCount, rating, reviewsCount, byFulfillment, topProducts, lowStock, daily);
    }
}
