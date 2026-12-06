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
    bool IsAvailable);

public record CartDto(string? CartId, List<CartItemDto> Items, int TotalQuantity, decimal SubTotal, decimal DiscountAmount);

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
    [StringLength(50)] string? PromoCode);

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
    string? ProductSlug);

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
    decimal TotalAmount,
    string? PromoCode,
    string CustomerFirstName,
    string CustomerLastName,
    string CustomerPhone,
    string CustomerEmail,
    Guid? UserId,
    List<OrderItemDto> Items);

public record DeliveryOptionDto(string Code, int Value, string NameUk, string NameEn);
public record DeliveryOptionsResponse(List<DeliveryOptionDto> DeliveryMethods, List<DeliveryOptionDto> PaymentMethods);
