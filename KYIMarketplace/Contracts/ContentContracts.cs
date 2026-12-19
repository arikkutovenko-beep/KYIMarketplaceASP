namespace KYIMarketplace.Contracts;

// ---------- Розсилка ----------
public record NewsletterSubscribeRequest([Required, EmailAddress, StringLength(256)] string Email);
public record NewsletterUnsubscribeRequest([Required, StringLength(64)] string Token);
public record NewsletterSubscriberDto(Guid Id, string Email, bool IsActive, DateTime SubscribedAt, DateTime? UnsubscribedAt);

// ---------- Нещодавно переглянуті ----------
/// <summary>Від найновішого до найстарішого. Один товар - відкрито сторінку; кілька - перенесення історії гостя після входу.</summary>
public record RecentlyViewedRequest([Required, MinLength(1), MaxLength(50)] List<Guid> ProductIds);

// ---------- Інформаційні сторінки ----------
public record InfoPageListItemDto(string Slug, string TitleUk, string TitleEn, int SortOrder);

/// <summary>ContentUk/ContentEn - Markdown.</summary>
public record InfoPageDto(
    Guid Id,
    string Slug,
    string TitleUk,
    string TitleEn,
    string ContentUk,
    string ContentEn,
    int SortOrder,
    bool IsPublished,
    DateTime UpdatedAt);

public record InfoPageRequest(
    [Required, StringLength(100), RegularExpression("^[a-z0-9]+(-[a-z0-9]+)*$", ErrorMessage = "Slug: лише a-z, 0-9 і дефіс.")] string Slug,
    [Required, StringLength(200)] string TitleUk,
    [StringLength(200)] string? TitleEn,
    [Required, StringLength(50000)] string ContentUk,
    [StringLength(50000)] string? ContentEn,
    int SortOrder,
    bool IsPublished);

// ---------- FAQ ----------
public record FaqItemDto(Guid Id, FaqCategory Category, string QuestionUk, string QuestionEn, string AnswerUk, string AnswerEn, int SortOrder, bool IsPublished);

public record FaqGroupDto(FaqCategory Category, List<FaqItemDto> Items);

public record FaqItemRequest(
    FaqCategory Category,
    [Required, StringLength(500)] string QuestionUk,
    [StringLength(500)] string? QuestionEn,
    [Required, StringLength(5000)] string AnswerUk,
    [StringLength(5000)] string? AnswerEn,
    int SortOrder,
    bool IsPublished);

// ---------- Форма "Напишіть нам" ----------
public record ContactMessageRequest(
    [Required, StringLength(100)] string Name,
    [Required, EmailAddress, StringLength(256)] string Email,
    [StringLength(32)] string? OrderNumber,
    ContactTopic Topic,
    [Required, StringLength(5000, MinimumLength = 10)] string Message);

public class ContactMessageQuery
{
    public ContactMessageStatus? Status { get; set; }
    public ContactTopic? Topic { get; set; }
    public string? Search { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public record ContactMessageDto(
    Guid Id,
    string Name,
    string Email,
    string? OrderNumber,
    Guid? OrderId,
    ContactTopic Topic,
    string Message,
    Guid? UserId,
    ContactMessageStatus Status,
    string? Reply,
    DateTime? RepliedAt,
    DateTime CreatedAt);

public record SetContactStatusRequest(ContactMessageStatus Status);
public record ContactReplyRequest([Required, StringLength(5000, MinimumLength = 2)] string Reply);

// ---------- Тарифи доставки ----------
public record DeliveryTariffDto(
    DeliveryMethod DeliveryMethod,
    decimal Price,
    decimal? FreeFrom,
    string EstimatedDaysUk,
    string EstimatedDaysEn,
    bool IsActive);

public record DeliveryTariffRequest(
    [Range(0, 100000)] decimal Price,
    [Range(0, 100000000)] decimal? FreeFrom,
    [StringLength(100)] string? EstimatedDaysUk,
    [StringLength(100)] string? EstimatedDaysEn,
    bool IsActive);

/// <summary>Розрахунок доставки для поточної суми кошика.</summary>
public record ShippingQuoteDto(DeliveryMethod DeliveryMethod, decimal Price, decimal? FreeFrom, decimal Cost, decimal? AmountToFree);
