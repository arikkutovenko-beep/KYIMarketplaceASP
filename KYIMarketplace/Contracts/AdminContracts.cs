namespace KYIMarketplace.Contracts;

// ---------- Users ----------
public record AdminUserDto(
    Guid Id,
    string Email,
    bool EmailConfirmed,
    string FirstName,
    string LastName,
    string? PhoneNumber,
    string Role,
    bool IsBlocked,
    DateTime CreatedAt,
    int OrdersCount);

public class AdminUserQuery
{
    public string? Search { get; set; }
    public UserRole? Role { get; set; }
    public bool? IsBlocked { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public record SetBlockedRequest(bool IsBlocked);
public record SetRoleRequest(UserRole Role);

// ---------- Orders ----------
public class AdminOrderQuery
{
    public OrderStatus? Status { get; set; }
    public string? Search { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public bool? IsPaid { get; set; }
    /// <summary>Лише замовлення, що містять товари цього продавця.</summary>
    public Guid? SellerId { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public record AdminOrderListItemDto(
    Guid Id,
    string OrderNumber,
    DateTime CreatedAt,
    OrderStatus Status,
    string CustomerName,
    string CustomerPhone,
    string CustomerEmail,
    decimal TotalAmount,
    bool IsPaid,
    PaymentMethod PaymentMethod,
    DeliveryMethod DeliveryMethod,
    int ItemsCount);

/// <summary>Comment - необов'язковий коментар до зміни статусу (видно в таймлайні замовлення).</summary>
public record UpdateOrderStatusRequest(OrderStatus Status, [StringLength(100)] string? TrackingNumber, [StringLength(500)] string? Comment = null);

// ---------- Categories ----------
public record AdminCategoryDto(Guid Id, string NameUk, string NameEn, string Slug, string? IconUrl, int DisplayOrder, Guid? ParentCategoryId, string? ImageUrl, bool IsPopular);
/// <summary>IsPopular = null - не змінювати.</summary>
public record CategoryRequest([Required, StringLength(200)] string NameUk, [StringLength(200)] string? NameEn, Guid? ParentCategoryId, int? DisplayOrder, bool? IsPopular = null);
public record ReorderItem(Guid Id, int DisplayOrder);
public record AttributeDefinitionRequest(
    [Required, StringLength(200)] string NameUk,
    [StringLength(200)] string? NameEn,
    [StringLength(50)] string? UnitUk,
    [StringLength(50)] string? UnitEn,
    bool IsFilterable = true,
    bool IsColor = false);

// ---------- Promo codes ----------
public record PromoCodeRequest(
    [Required, StringLength(50, MinimumLength = 3)] string Code,
    [Range(0.01, 100)] decimal DiscountPercent,
    decimal? MaxDiscountAmount,
    [Range(0, 100000000)] decimal MinOrderAmount,
    DateTime ValidFrom,
    DateTime ValidTo,
    int? UsageLimit,
    bool IsActive = true);

public record PromoCodeDto(
    Guid Id,
    string Code,
    decimal DiscountPercent,
    decimal? MaxDiscountAmount,
    decimal MinOrderAmount,
    DateTime ValidFrom,
    DateTime ValidTo,
    int? UsageLimit,
    int UsedCount,
    bool IsActive);

// ---------- Banners ----------
public class BannerForm
{
    [Required, StringLength(200)]
    public string TitleUk { get; set; } = string.Empty;

    [StringLength(200)]
    public string? TitleEn { get; set; }

    [Required, StringLength(1000)]
    public string TargetUrl { get; set; } = string.Empty;

    /// <summary>Hero - слайдер, Promo - бічний банер, Collection - нова колекція, Wide - широкий банер, Search - блок у пошуку.</summary>
    public BannerPlacement Placement { get; set; } = BannerPlacement.Hero;

    [StringLength(500)]
    public string? SubtitleUk { get; set; }

    [StringLength(500)]
    public string? SubtitleEn { get; set; }

    [StringLength(100)]
    public string? ButtonTextUk { get; set; }

    [StringLength(100)]
    public string? ButtonTextEn { get; set; }

    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public IFormFile? Image { get; set; }
}

// ---------- Moderation ----------
public class ModerationQuery
{
    public ModerationStatus? Status { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public record SetModerationStatusRequest(ModerationStatus Status);
public record ResolveComplaintRequest(bool Accept, bool BlockAuthor);

public record AdminReviewDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    Guid UserId,
    string AuthorName,
    int Rating,
    string Comment,
    string? Pros,
    string? Cons,
    ModerationStatus Status,
    DateTime CreatedAt,
    List<string> Images,
    int PendingComplaints);

public record AdminQuestionDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    Guid UserId,
    string AuthorName,
    string QuestionText,
    ModerationStatus Status,
    DateTime CreatedAt,
    int AnswersCount);

public record AdminComplaintDto(
    Guid Id,
    Guid ComplainantId,
    string Reason,
    ModerationStatus Status,
    DateTime CreatedAt,
    string TargetType,
    Guid? TargetId,
    Guid? TargetAuthorId,
    string? TargetText);

// ---------- Analytics ----------
public record PopularProductDto(Guid ProductVariantId, string Name, int QuantitySold, decimal Revenue);
public record DailyStatDto(DateTime Date, int Orders, decimal Revenue);
public record StatusCountDto(OrderStatus Status, int Count);

public record AnalyticsDto(
    DateTime From,
    DateTime To,
    int OrdersCount,
    decimal Revenue,
    decimal AverageOrderValue,
    int NewUsers,
    List<StatusCountDto> OrdersByStatus,
    List<PopularProductDto> PopularProducts,
    List<DailyStatDto> Daily);

// ---------- Product management (admin + seller) ----------
public record VariantInput(
    [Required, StringLength(64)] string Sku,
    [StringLength(200)] string? VariantNameUk,
    [StringLength(200)] string? VariantNameEn,
    [Range(0.01, 100000000)] decimal Price,
    decimal? OldPrice,
    [Range(0, 1000000)] int StockQuantity,
    bool IsDefault);

public record ProductAttributeInput(Guid AttributeDefinitionId, [Required, StringLength(500)] string ValueUk, [StringLength(500)] string? ValueEn);

public record CreateProductRequest(
    [Required, StringLength(300)] string NameUk,
    [StringLength(300)] string? NameEn,
    [StringLength(10000)] string? DescriptionUk,
    [StringLength(10000)] string? DescriptionEn,
    Guid CategoryId,
    Guid BrandId,
    Guid? SellerId,
    bool IsActive,
    [Required, MinLength(1)] List<VariantInput> Variants,
    List<ProductAttributeInput>? Attributes,
    [StringLength(200)] string? ShortDescriptionUk = null,
    [StringLength(200)] string? ShortDescriptionEn = null);

/// <summary>Attributes / ShortDescription = null - не змінювати; порожній список / рядок - очистити.</summary>
public record UpdateProductRequest(
    [Required, StringLength(300)] string NameUk,
    [StringLength(300)] string? NameEn,
    [StringLength(10000)] string? DescriptionUk,
    [StringLength(10000)] string? DescriptionEn,
    Guid CategoryId,
    Guid BrandId,
    bool IsActive,
    List<ProductAttributeInput>? Attributes,
    [StringLength(200)] string? ShortDescriptionUk = null,
    [StringLength(200)] string? ShortDescriptionEn = null);

public record SetActiveRequest(bool IsActive);

public class ManagedProductQuery
{
    public string? Q { get; set; }
    public Guid? CategoryId { get; set; }
    public Guid? SellerId { get; set; }   // тільки для адміна
    public bool? IsActive { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public record ManagedProductListItemDto(
    Guid Id,
    string Slug,
    string NameUk,
    string? ImageUrl,
    string CategoryName,
    string BrandName,
    string SellerName,
    decimal? MinPrice,
    int TotalStock,
    bool IsActive,
    DateTime CreatedAt,
    int SalesCount,
    double AverageRating);

public record ManagedProductDto(
    Guid Id,
    string Slug,
    string NameUk,
    string NameEn,
    string DescriptionUk,
    string DescriptionEn,
    Guid CategoryId,
    Guid BrandId,
    Guid SellerId,
    bool IsActive,
    int SalesCount,
    double AverageRating,
    int ReviewsCount,
    DateTime CreatedAt,
    List<VariantDto> Variants,
    List<ProductAttributeDto> Attributes,
    string? ShortDescriptionUk,
    string? ShortDescriptionEn);

public record ApplyDiscountRequest(
    [Range(1, 90)] decimal Percent,
    Guid? CategoryId,
    List<Guid>? ProductIds,
    Guid? SellerId,
    Guid? BrandId);

public record ClearDiscountRequest(Guid? CategoryId, List<Guid>? ProductIds, Guid? SellerId, Guid? BrandId);
