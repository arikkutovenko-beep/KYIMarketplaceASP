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
        p.Variants.OrderBy(v => v.Price).Select(v => v.Price).FirstOrDefault(),
        p.Variants.OrderBy(v => v.Price).Select(v => v.OldPrice).FirstOrDefault(),
        p.Variants.Any(v => v.StockQuantity > 0),
        p.AverageRating,
        p.ReviewsCount,
        p.Brand.Name,
        p.SellerId,
        p.Seller.Name,
        p.CreatedAt);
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
                .Select(s => new SellerInfoDto(s.Id, s.Name, s.Description, s.LogoUrl, s.Rating))
                .FirstOrDefaultAsync(ct);
        }

        return new UserProfileDto(u.Id, u.Email, u.EmailConfirmed, u.FirstName, u.LastName, u.PhoneNumber,
            u.AvatarUrl, u.Role.ToString(), u.PasswordHash != null, seller, u.CreatedAt);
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

        return orders.Select(o => new OrderDto(
            o.Id, o.OrderNumber, o.Status, o.CreatedAt, o.DeliveryMethod, o.PaymentMethod, o.IsPaid,
            o.DeliveryCity, o.DeliveryAddress, o.TrackingNumber, o.SubTotal, o.DiscountAmount, o.TotalAmount,
            o.PromoCode?.Code, o.CustomerFirstName, o.CustomerLastName, o.CustomerPhone, o.CustomerEmail, o.UserId,
            o.Items.OrderBy(i => i.CreatedAt).Select(i =>
            {
                info.TryGetValue(i.ProductVariantId, out var x);
                return new OrderItemDto(i.ProductVariantId, i.ProductNameSnapshot, i.UnitPriceSnapshot,
                    i.Quantity, i.UnitPriceSnapshot * i.Quantity, x?.Image, x?.Slug);
            }).ToList())).ToList();
    }
}

public static class OrderStockHelper
{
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
    }
}
