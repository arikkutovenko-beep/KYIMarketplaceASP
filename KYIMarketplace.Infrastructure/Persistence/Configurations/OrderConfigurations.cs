using KYIMarketplace.Domain.Entities.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using static KYIMarketplace.Infrastructure.Persistence.Configurations.ConfigurationConstants;

namespace KYIMarketplace.Infrastructure.Persistence.Configurations;

public class CartConfiguration : IEntityTypeConfiguration<Cart>
{
    public void Configure(EntityTypeBuilder<Cart> b)
    {
        b.Property(c => c.AnonymousId).HasMaxLength(64);

        // у користувача один кошик
        b.HasIndex(c => c.UserId).IsUnique().HasFilter("\"UserId\" IS NOT NULL AND \"IsDeleted\" = false");

        b.HasOne(c => c.User).WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(c => c.Items).WithOne(i => i.Cart).HasForeignKey(i => i.CartId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class CartItemConfiguration : IEntityTypeConfiguration<CartItem>
{
    public void Configure(EntityTypeBuilder<CartItem> b)
    {
        b.HasIndex(i => new { i.CartId, i.ProductVariantId }).IsUnique().HasFilter(NotDeleted);
        b.HasOne(i => i.ProductVariant).WithMany().HasForeignKey(i => i.ProductVariantId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class SavedCartItemConfiguration : IEntityTypeConfiguration<SavedCartItem>
{
    public void Configure(EntityTypeBuilder<SavedCartItem> b)
    {
        b.HasIndex(i => new { i.UserId, i.ProductVariantId }).IsUnique().HasFilter(NotDeleted);
        b.HasOne(i => i.User).WithMany().HasForeignKey(i => i.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(i => i.ProductVariant).WithMany().HasForeignKey(i => i.ProductVariantId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> b)
    {
        b.Property(o => o.OrderNumber).HasMaxLength(32).IsRequired();
        b.Property(o => o.CustomerFirstName).HasMaxLength(100).IsRequired();
        b.Property(o => o.CustomerLastName).HasMaxLength(100).IsRequired();
        b.Property(o => o.CustomerPhone).HasMaxLength(20).IsRequired();
        b.Property(o => o.CustomerEmail).HasMaxLength(256).IsRequired();
        b.Property(o => o.DeliveryCity).HasMaxLength(200);
        b.Property(o => o.DeliveryAddress).HasMaxLength(500);
        b.Property(o => o.TrackingNumber).HasMaxLength(100);
        b.Property(o => o.Status).HasConversion<int>();
        b.Property(o => o.DeliveryMethod).HasConversion<int>();
        b.Property(o => o.PaymentMethod).HasConversion<int>();
        b.Property(o => o.SubTotal).HasPrecision(MoneyPrecision, MoneyScale);
        b.Property(o => o.DiscountAmount).HasPrecision(MoneyPrecision, MoneyScale);
        b.Property(o => o.TotalAmount).HasPrecision(MoneyPrecision, MoneyScale);
        b.Property(o => o.ShippingCost).HasPrecision(MoneyPrecision, MoneyScale);
        b.Property(o => o.GiftWrapCost).HasPrecision(MoneyPrecision, MoneyScale);
        b.Property(o => o.CustomerNote).HasMaxLength(500);

        b.HasIndex(o => o.OrderNumber).IsUnique();
        // історія замовлень покупця
        b.HasIndex(o => new { o.UserId, o.CreatedAt });
        // адмінка/аналітика: фільтр за статусом і періодом
        b.HasIndex(o => new { o.Status, o.CreatedAt });
        b.HasIndex(o => o.CreatedAt);
        // відстеження замовлення гостем (номер + email)
        b.HasIndex(o => o.CustomerEmail);

        // замовлення - фінансовий документ: не видаляється разом з користувачем/промокодом
        b.HasOne(o => o.User).WithMany().HasForeignKey(o => o.UserId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(o => o.PromoCode).WithMany().HasForeignKey(o => o.PromoCodeId).OnDelete(DeleteBehavior.SetNull);
        b.HasMany(o => o.Items).WithOne(i => i.Order).HasForeignKey(i => i.OrderId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(o => o.StatusHistory).WithOne(h => h.Order).HasForeignKey(h => h.OrderId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class OrderStatusHistoryConfiguration : IEntityTypeConfiguration<OrderStatusHistory>
{
    public void Configure(EntityTypeBuilder<OrderStatusHistory> b)
    {
        b.ToTable("OrderStatusHistory");
        b.Property(h => h.Status).HasConversion<int>();
        b.Property(h => h.Comment).HasMaxLength(500);

        b.HasIndex(h => new { h.OrderId, h.CreatedAt });
    }
}

public class DeliveryTariffConfiguration : IEntityTypeConfiguration<DeliveryTariff>
{
    public void Configure(EntityTypeBuilder<DeliveryTariff> b)
    {
        b.Property(t => t.DeliveryMethod).HasConversion<int>();
        b.Property(t => t.Price).HasPrecision(MoneyPrecision, MoneyScale);
        b.Property(t => t.FreeFrom).HasPrecision(MoneyPrecision, MoneyScale);
        b.Property(t => t.EstimatedDaysUk).HasMaxLength(100);
        b.Property(t => t.EstimatedDaysEn).HasMaxLength(100);
        b.ToTable(t => t.HasCheckConstraint("CK_DeliveryTariffs_Price", "\"Price\" >= 0"));

        // один тариф на спосіб доставки
        b.HasIndex(t => t.DeliveryMethod).IsUnique().HasFilter(NotDeleted);
    }
}

public class OrderItemConfiguration : IEntityTypeConfiguration<OrderItem>
{
    public void Configure(EntityTypeBuilder<OrderItem> b)
    {
        b.Property(i => i.ProductNameSnapshot).HasMaxLength(500).IsRequired();
        b.Property(i => i.UnitPriceSnapshot).HasPrecision(MoneyPrecision, MoneyScale);
        b.Property(i => i.TrackingNumber).HasMaxLength(100);
        b.Property(i => i.FulfillmentStatus).HasConversion<int>();

        // кабінет продавця: його продажі
        b.HasIndex(i => new { i.SellerId, i.OrderId });
        b.HasIndex(i => i.ProductVariantId);

        // товар/продавця не можна фізично видалити, якщо вони є в замовленнях (використовується soft delete)
        b.HasOne(i => i.ProductVariant).WithMany().HasForeignKey(i => i.ProductVariantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(i => i.Seller).WithMany().HasForeignKey(i => i.SellerId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PromoCodeConfiguration : IEntityTypeConfiguration<PromoCode>
{
    public void Configure(EntityTypeBuilder<PromoCode> b)
    {
        b.Property(p => p.Code).HasMaxLength(50).IsRequired();
        b.Property(p => p.DiscountPercent).HasPrecision(5, 2);
        b.Property(p => p.MaxDiscountAmount).HasPrecision(MoneyPrecision, MoneyScale);
        b.Property(p => p.MinOrderAmount).HasPrecision(MoneyPrecision, MoneyScale);

        b.HasIndex(p => p.Code).IsUnique().HasFilter(NotDeleted);
    }
}
