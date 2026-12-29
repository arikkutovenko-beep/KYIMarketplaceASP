namespace KYIMarketplace.Contracts;

// ---------- Cart ----------
public record AddCartItemRequest([Required] Guid VariantId, [Range(1, 99)] int Quantity);
public record UpdateCartItemRequest([Range(0, 99)] int Quantity);

public record CartItemDto(
    Guid VariantId,
    Guid ProductId,
    string ProductSlug,
    string NameUk,
    string NameEn,
    string VariantNameUk,
    string VariantNameEn,
    string Sku,
    string? ImageUrl,
    decimal UnitPrice,
    decimal? OldPrice,
    int Quantity,
    int StockQuantity,
    decimal LineTotal,
    bool IsAvailable,
    string BrandName,
    string? ShortDescriptionUk,
    string? ShortDescriptionEn,
    string? ColorHex);

/// <summary>SavedItems - товари, відкладені "на потім" (не входять у суму й не оформлюються).</summary>
public record CartDto(string? CartId, List<CartItemDto> Items, int TotalQuantity, decimal SubTotal, decimal DiscountAmount, List<CartItemDto> SavedItems);

/// <summary>DeliveryMethod не вказано - рахуємо за першим доступним способом доставки.</summary>
public record CartSummaryRequest([StringLength(50)] string? PromoCode = null, DeliveryMethod? DeliveryMethod = null, bool GiftWrap = false);

/// <summary>
/// Блок "Order summary". Total = SubTotal - PromoDiscount + GiftWrapCost + ShippingCost (так само рахує checkout).
/// YouSave = ProductDiscount (різниця зі старими цінами) + PromoDiscount. GiftWrapPrice - ціна пакування, навіть якщо його не обрано.
/// FreeDeliveryFrom / AmountToFreeDelivery - для смужки "до безкоштовної доставки".
/// </summary>
public record CartSummaryDto(
    int TotalQuantity,
    decimal SubTotal,
    decimal ProductDiscount,
    string? PromoCode,
    decimal PromoDiscount,
    string? PromoError,
    decimal GiftWrapPrice,
    decimal GiftWrapCost,
    DeliveryMethod? DeliveryMethod,
    decimal ShippingCost,
    decimal? FreeDeliveryFrom,
    decimal? AmountToFreeDelivery,
    decimal Total,
    decimal YouSave);

// ---------- Orders ----------
public record CheckoutRequest(
    [Required, StringLength(100)] string FirstName,
    [Required, StringLength(100)] string LastName,
    [Required, Phone] string Phone,
    [Required, EmailAddress] string Email,
    DeliveryMethod DeliveryMethod,
    PaymentMethod PaymentMethod,
    [StringLength(200)] string? DeliveryCity,
    [StringLength(500)] string? DeliveryAddress,
    [StringLength(50)] string? PromoCode,
    bool GiftWrap = false,
    [StringLength(500)] string? Note = null);

public record CheckoutResponse(Guid OrderId, string OrderNumber, decimal TotalAmount, string? PaymentUrl);

public record ValidatePromoRequest([Required, StringLength(50)] string Code);
public record ValidatePromoResponse(bool IsValid, decimal DiscountAmount, decimal TotalAfterDiscount, string? Message);

public record PayRequest([Required] string OrderNumber, [Required, EmailAddress] string Email);

public record OrderItemDto(
    Guid ProductVariantId,
    string Name,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal,
    string? ImageUrl,
    string? ProductSlug,
    Guid SellerId,
    string? SellerName,
    FulfillmentStatus FulfillmentStatus,
    string? TrackingNumber);

public record OrderDto(
    Guid Id,
    string OrderNumber,
    OrderStatus Status,
    DateTime CreatedAt,
    DeliveryMethod DeliveryMethod,
    PaymentMethod PaymentMethod,
    bool IsPaid,
    string DeliveryCity,
    string DeliveryAddress,
    string? TrackingNumber,
    decimal SubTotal,
    decimal DiscountAmount,
    decimal ShippingCost,
    decimal TotalAmount,
    string? PromoCode,
    string CustomerFirstName,
    string CustomerLastName,
    string CustomerPhone,
    string CustomerEmail,
    Guid? UserId,
    List<OrderItemDto> Items,
    List<OrderTimelineEntryDto> Timeline,
    bool GiftWrap,
    decimal GiftWrapCost,
    string? CustomerNote);

/// <summary>Запис таймлайну замовлення: статус і момент, коли він був встановлений.</summary>
public record OrderTimelineEntryDto(OrderStatus Status, DateTime ChangedAt, string? Comment);

/// <summary>Price/FreeFrom/EstimatedDays - з тарифу доставки (для способів оплати - null).</summary>
public record DeliveryOptionDto(string Code, int Value, string NameUk, string NameEn,
    decimal? Price = null, decimal? FreeFrom = null, string? EstimatedDaysUk = null, string? EstimatedDaysEn = null);
public record DeliveryOptionsResponse(List<DeliveryOptionDto> DeliveryMethods, List<DeliveryOptionDto> PaymentMethods);
