using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Entities.Catalog;
using KYIMarketplace.Domain.Enums;

namespace KYIMarketplace.Domain.Entities.Orders;

public class OrderItem : BaseEntity
{
    public Guid OrderId { get; set; }
    public Order Order { get; set; } = null!;

    public Guid ProductVariantId { get; set; }
    public ProductVariant ProductVariant { get; set; } = null!;

    public string ProductNameSnapshot { get; set; } = string.Empty;
    public decimal UnitPriceSnapshot { get; set; }
    public int Quantity { get; set; }

    // Продавець позиції (знімок на момент замовлення) - замовлення може містити товари кількох продавців
    public Guid SellerId { get; set; }
    public Seller Seller { get; set; } = null!;

    public FulfillmentStatus FulfillmentStatus { get; set; } = FulfillmentStatus.New;
    /// <summary>ТТН відправлення продавця (кожен продавець відправляє свою частину окремо).</summary>
    public string? TrackingNumber { get; set; }
}