using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Entities.Users;
using KYIMarketplace.Domain.Enums;

namespace KYIMarketplace.Domain.Entities.Orders;

public class Order : BaseEntity
{
    public string OrderNumber { get; set; } = string.Empty;

    public Guid? UserId { get; set; }
    public ApplicationUser? User { get; set; }

    public string CustomerFirstName { get; set; } = string.Empty;
    public string CustomerLastName { get; set; } = string.Empty;
    public string CustomerPhone { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;

    public OrderStatus Status { get; set; } = OrderStatus.New;
    public DeliveryMethod DeliveryMethod { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public bool IsPaid { get; set; }

    public string DeliveryCity { get; set; } = string.Empty;
    public string DeliveryAddress { get; set; } = string.Empty;
    public string? TrackingNumber { get; set; }

    public decimal SubTotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TotalAmount { get; set; }

    public Guid? PromoCodeId { get; set; }
    public PromoCode? PromoCode { get; set; }

    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();

    /// <summary>Вартість доставки (за тарифом способу доставки; 0, якщо сума досягла порогу безкоштовної доставки).</summary>
    public decimal ShippingCost { get; set; }

    /// <summary>Подарункове пакування та його вартість на момент замовлення (включена в TotalAmount).</summary>
    public bool GiftWrap { get; set; }
    public decimal GiftWrapCost { get; set; }

    /// <summary>Коментар покупця до замовлення.</summary>
    public string? CustomerNote { get; set; }

    /// <summary>Історія статусів - таймлайн замовлення (оформлено / підтверджено / відправлено / доставлено).</summary>
    public ICollection<OrderStatusHistory> StatusHistory { get; set; } = new List<OrderStatusHistory>();
}