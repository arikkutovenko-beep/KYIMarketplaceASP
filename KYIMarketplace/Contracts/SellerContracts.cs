namespace KYIMarketplace.Contracts;

// ---------- Адмінка: модерація магазинів ----------
public class AdminSellerQuery
{
    public string? Search { get; set; }
    public SellerStatus? Status { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public record AdminSellerListItemDto(
    Guid Id,
    string Name,
    string? LogoUrl,
    SellerStatus Status,
    string? StatusReason,
    DateTime? StatusChangedAt,
    bool IsOfficialPlatform,
    double Rating,
    Guid? UserId,
    string? OwnerEmail,
    string? OwnerName,
    string? OwnerPhone,
    bool OwnerEmailConfirmed,
    int ProductsCount,
    DateTime CreatedAt);

public record AdminSellerDto(
    Guid Id,
    string Name,
    string? Description,
    string? LogoUrl,
    SellerStatus Status,
    string? StatusReason,
    DateTime? StatusChangedAt,
    bool IsOfficialPlatform,
    double Rating,
    Guid? UserId,
    string? OwnerEmail,
    string? OwnerName,
    string? OwnerPhone,
    bool OwnerEmailConfirmed,
    bool OwnerBlocked,
    int ProductsCount,
    int ActiveProductsCount,
    int OrdersCount,
    decimal Revenue,
    DateTime CreatedAt);

/// <summary>Причина обов'язкова для відхилення та блокування.</summary>
public record SellerDecisionRequest([StringLength(1000)] string? Reason);

public record SellerStatusCountDto(SellerStatus Status, int Count);

// ---------- Публічна сторінка магазину ----------
public record PublicSellerDto(
    Guid Id,
    string Name,
    string? Description,
    string? LogoUrl,
    double Rating,
    int ReviewsCount,
    int ProductsCount,
    bool IsOfficialPlatform,
    DateTime CreatedAt);

// ---------- Кабінет продавця: замовлення ----------
public class SellerOrderQuery
{
    public OrderStatus? Status { get; set; }
    public FulfillmentStatus? Fulfillment { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public string? Search { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public record SellerOrderItemDto(
    Guid Id,
    Guid ProductVariantId,
    string Name,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal,
    string? ImageUrl,
    string? ProductSlug,
    FulfillmentStatus FulfillmentStatus,
    string? TrackingNumber);

/// <summary>Замовлення очима продавця: лише його позиції та його сума (без чужих товарів і промокодів).</summary>
public record SellerOrderDto(
    Guid Id,
    string OrderNumber,
    DateTime CreatedAt,
    OrderStatus OrderStatus,
    FulfillmentStatus FulfillmentStatus,
    bool IsPaid,
    PaymentMethod PaymentMethod,
    DeliveryMethod DeliveryMethod,
    string DeliveryCity,
    string DeliveryAddress,
    string CustomerName,
    string CustomerPhone,
    string CustomerEmail,
    int ItemsCount,
    decimal SellerTotal,
    List<SellerOrderItemDto> Items,
    bool GiftWrap,
    string? CustomerNote);

public record UpdateFulfillmentRequest(FulfillmentStatus Status, [StringLength(100)] string? TrackingNumber);

// ---------- Кабінет продавця: аналітика ----------
public record SellerTopProductDto(Guid ProductId, string Name, string? ImageUrl, int QuantitySold, decimal Revenue);
public record SellerLowStockDto(Guid ProductId, Guid VariantId, string Name, string Sku, int StockQuantity);
public record FulfillmentCountDto(FulfillmentStatus Status, int Count);

public record SellerAnalyticsDto(
    DateTime From,
    DateTime To,
    int OrdersCount,
    int ItemsSold,
    decimal Revenue,
    decimal AverageOrderValue,
    int CancelledOrders,
    int ProductsCount,
    int ActiveProductsCount,
    double Rating,
    int ReviewsCount,
    List<FulfillmentCountDto> ByFulfillment,
    List<SellerTopProductDto> TopProducts,
    List<SellerLowStockDto> LowStock,
    List<DailyStatDto> Daily);

// ---------- Валюти ----------
public record CurrencyDto(string Code, string Symbol, string NameUk, string NameEn, decimal RateToBase, bool IsBase);

public record UpdateCurrencyRequest(
    [Range(0.000001, 1000000)] decimal RateToBase,
    [StringLength(8)] string? Symbol,
    bool? IsActive);
