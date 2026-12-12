using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Enums;

namespace KYIMarketplace.Domain.Entities.Orders;

/// <summary>Запис історії статусу замовлення (CreatedAt - момент зміни).</summary>
public class OrderStatusHistory : BaseEntity
{
    public Guid OrderId { get; set; }
    public Order Order { get; set; } = null!;

    public OrderStatus Status { get; set; }
    public string? Comment { get; set; }

    /// <summary>Хто змінив статус (null - система або гість).</summary>
    public Guid? ChangedByUserId { get; set; }
}
