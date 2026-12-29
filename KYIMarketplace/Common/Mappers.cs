using System.Linq.Expressions;

namespace KYIMarketplace.Common;

public static class ProductProjections
{
    /// <summary>Проєкція картки товару для списків (один запит, без N+1).</summary>
    public static readonly Expression<Func<Product, ProductListItemDto>> ListItem = p => new ProductListItemDto(
        p.Id,
        p.Slug,
        p.NameUk,
        p.NameEn,
        p.Variants.SelectMany(v => v.Images).OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(),
        p.Variants.OrderByDescending(v => v.StockQuantity > 0).ThenBy(v => v.Price).ThenBy(v => v.Id).Select(v => v.Price).FirstOrDefault(),
        p.Variants.OrderByDescending(v => v.StockQuantity > 0).ThenBy(v => v.Price).ThenBy(v => v.Id).Select(v => v.OldPrice).FirstOrDefault(),
        p.Variants.Any(v => v.StockQuantity > 0),
        p.AverageRating,
        p.ReviewsCount,
        p.Brand.Name,
        p.SellerId,
        p.Seller.Name,
        p.CreatedAt,
        p.CategoryId,
        p.Variants.OrderByDescending(v => v.StockQuantity > 0).ThenBy(v => v.Price).ThenBy(v => v.Id).Select(v => (Guid?)v.Id).FirstOrDefault(),
        p.Variants.OrderByDescending(v => v.StockQuantity > 0).ThenBy(v => v.Price).ThenBy(v => v.Id).Select(v => v.StockQuantity).FirstOrDefault(),
        p.SalesCount,
        p.ShortDescriptionUk,
        p.ShortDescriptionEn);

    /// <summary>Товари, які видно покупцям.</summary>
    public static IQueryable<Product> Visible(this IQueryable<Product> q) =>
        q.Where(p => p.IsActive && p.Seller.Status == SellerStatus.Approved);

    /// <summary>Картки за списком id зі збереженням порядку (недоступні товари пропускаються).</summary>
    public static async Task<List<ProductListItemDto>> ByIdsAsync(IApplicationDbContext db, IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return new List<ProductListItemDto>();
        var found = (await db.Products.AsNoTracking().Visible().Where(p => ids.Contains(p.Id)).Select(ListItem).ToListAsync(ct))
            .ToDictionary(p => p.Id);
        return ids.Distinct().Where(found.ContainsKey).Select(id => found[id]).ToList();
    }
}

public static class BannerMapper
{
    public static readonly Expression<Func<Banner, BannerDto>> Projection = b => new BannerDto(
        b.Id, b.TitleUk, b.TitleEn, b.ImageUrl, b.TargetUrl, b.SortOrder, b.IsActive,
        b.Placement, b.SubtitleUk, b.SubtitleEn, b.ButtonTextUk, b.ButtonTextEn);

    public static readonly Func<Banner, BannerDto> ToDto = Projection.Compile();
}

public static class SellerMapper
{
    public static readonly Expression<Func<Seller, SellerInfoDto>> Info = s =>
        new SellerInfoDto(s.Id, s.Name, s.Description, s.LogoUrl, s.Rating, s.Status, s.StatusReason);

    public static SellerInfoDto ToInfo(Seller s) =>
        new(s.Id, s.Name, s.Description, s.LogoUrl, s.Rating, s.Status, s.StatusReason);
}

public static class UserMapper
{
    public static async Task<UserProfileDto> ToProfileAsync(IApplicationDbContext db, ApplicationUser u, CancellationToken ct)
    {
        SellerInfoDto? seller = null;
        if (u.Role == UserRole.Seller)
        {
            seller = await db.Sellers.AsNoTracking()
                .Where(s => s.UserId == u.Id)
                .Select(SellerMapper.Info)
                .FirstOrDefaultAsync(ct);
        }

        return new UserProfileDto(u.Id, u.Email, u.EmailConfirmed, u.FirstName, u.LastName, u.PhoneNumber,
            u.AvatarUrl, u.Role.ToString(), u.PasswordHash != null, seller, u.CreatedAt,
            u.BirthDate, u.MarketingOptIn, u.TermsAcceptedAt);
    }

    public static AddressDto ToDto(UserAddress a) =>
        new(a.Id, a.CityRef, a.CityName, a.WarehouseRef, a.WarehouseDescription, a.StreetAddress, a.IsDefault);
}

public static class OrderMapper
{
    /// <summary>Замовлення мають бути завантажені з Items (і за потреби PromoCode).</summary>
    public static async Task<List<OrderDto>> MapAsync(IApplicationDbContext db, IReadOnlyCollection<Order> orders, CancellationToken ct)
    {
        var variantIds = orders.SelectMany(o => o.Items).Select(i => i.ProductVariantId).Distinct().ToList();

        // IgnoreQueryFilters - щоб видалені товари не зникали з історії замовлень
        var info = (await db.ProductVariants.IgnoreQueryFilters().AsNoTracking()
            .Where(v => variantIds.Contains(v.Id))
            .Select(v => new
            {
                v.Id,
                Slug = v.Product.Slug,
                Image = v.Images.OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault()
            })
            .ToListAsync(ct)).ToDictionary(x => x.Id);

        var sellerIds = orders.SelectMany(o => o.Items).Select(i => i.SellerId).Distinct().ToList();
        var sellers = await db.Sellers.IgnoreQueryFilters().AsNoTracking()
            .Where(s => sellerIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Name, ct);

        var orderIds = orders.Select(o => o.Id).ToList();
        var history = (await db.OrderStatusHistory.AsNoTracking()
            .Where(h => orderIds.Contains(h.OrderId))
            .OrderBy(h => h.CreatedAt)
            .Select(h => new { h.OrderId, Entry = new OrderTimelineEntryDto(h.Status, h.CreatedAt, h.Comment) })
            .ToListAsync(ct))
            .GroupBy(h => h.OrderId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Entry).ToList());

        return orders.Select(o => new OrderDto(
            o.Id, o.OrderNumber, o.Status, o.CreatedAt, o.DeliveryMethod, o.PaymentMethod, o.IsPaid,
            o.DeliveryCity, o.DeliveryAddress, o.TrackingNumber, o.SubTotal, o.DiscountAmount, o.ShippingCost, o.TotalAmount,
            o.PromoCode?.Code, o.CustomerFirstName, o.CustomerLastName, o.CustomerPhone, o.CustomerEmail, o.UserId,
            o.Items.OrderBy(i => i.CreatedAt).Select(i =>
            {
                info.TryGetValue(i.ProductVariantId, out var x);
                return new OrderItemDto(i.ProductVariantId, i.ProductNameSnapshot, i.UnitPriceSnapshot,
                    i.Quantity, i.UnitPriceSnapshot * i.Quantity, x?.Image, x?.Slug,
                    i.SellerId, sellers.GetValueOrDefault(i.SellerId), i.FulfillmentStatus, i.TrackingNumber);
            }).ToList(),
            history.GetValueOrDefault(o.Id) ?? new List<OrderTimelineEntryDto> { new(o.Status, o.CreatedAt, null) },
            o.GiftWrap, o.GiftWrapCost, o.CustomerNote)).ToList();
    }
}

public static class OrderStockHelper
{
    /// <summary>
    /// Блокує рядок замовлення до кінця транзакції: два одночасні скасування не повернуть товар на склад двічі.
    /// Викликати до завантаження замовлення.
    /// </summary>
    public static Task LockAsync(IApplicationDbContext db, Guid orderId, CancellationToken ct) =>
        db.Orders.Where(o => o.Id == orderId).ExecuteUpdateAsync(s => s.SetProperty(o => o.UpdatedAt, DateTime.UtcNow), ct);

    /// <summary>Повертає товар на склад (скасування/повернення) і зменшує лічильник продажів.</summary>
    public static async Task RestoreStockAsync(IApplicationDbContext db, Order order, CancellationToken ct)
    {
        foreach (var item in order.Items)
        {
            var qty = item.Quantity;
            var variantId = item.ProductVariantId;

            await db.ProductVariants.IgnoreQueryFilters()
                .Where(v => v.Id == variantId)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.StockQuantity, v => v.StockQuantity + qty), ct);

            await db.Products.IgnoreQueryFilters()
                .Where(p => p.Variants.Any(v => v.Id == variantId) && p.SalesCount >= qty)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.SalesCount, p => p.SalesCount - qty), ct);
        }
    }
}

public static class RatingHelper
{
    /// <summary>Перерахунок рейтингу товару та рейтингу його продавця (за всіма схваленими відгуками на товари магазину).</summary>
    public static async Task RecalculateAsync(IApplicationDbContext db, Guid productId, CancellationToken ct)
    {
        var stats = await db.Reviews
            .Where(r => r.ProductId == productId && r.Status == ModerationStatus.Approved)
            .GroupBy(r => 1)
            .Select(g => new { Count = g.Count(), Avg = g.Average(r => (double)r.Rating) })
            .FirstOrDefaultAsync(ct);

        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId, ct);
        if (product == null) return;

        product.ReviewsCount = stats?.Count ?? 0;
        product.AverageRating = stats == null ? 0 : Math.Round(stats.Avg, 2);
        await db.SaveChangesAsync(ct);

        await RecalculateSellerAsync(db, product.SellerId, ct);
    }

    public static async Task RecalculateSellerAsync(IApplicationDbContext db, Guid sellerId, CancellationToken ct)
    {
        var avg = await db.Reviews
            .Where(r => r.Product.SellerId == sellerId && r.Status == ModerationStatus.Approved)
            .AverageAsync(r => (double?)r.Rating, ct);

        var seller = await db.Sellers.FirstOrDefaultAsync(s => s.Id == sellerId, ct);
        if (seller == null) return;

        // офіційний магазин без відгуків зберігає стартовий рейтинг
        if (avg == null && seller.IsOfficialPlatform) return;

        seller.Rating = avg == null ? 0 : Math.Round(avg.Value, 2);
        await db.SaveChangesAsync(ct);
    }
}
