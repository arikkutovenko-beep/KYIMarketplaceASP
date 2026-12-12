namespace KYIMarketplace.Contracts;

public class CreateReviewForm
{
    [Range(1, 5)]
    public int Rating { get; set; }

    [Required, StringLength(4000)]
    public string Comment { get; set; } = string.Empty;

    [StringLength(2000)]
    public string? Pros { get; set; }

    [StringLength(2000)]
    public string? Cons { get; set; }

    public List<IFormFile>? Images { get; set; }
}

public record UpdateReviewRequest(
    [Range(1, 5)] int Rating,
    [Required, StringLength(4000)] string Comment,
    [StringLength(2000)] string? Pros,
    [StringLength(2000)] string? Cons);

public record ReviewDto(
    Guid Id,
    Guid ProductId,
    string AuthorName,
    string? AuthorAvatarUrl,
    int Rating,
    string Comment,
    string? Pros,
    string? Cons,
    bool IsVerifiedPurchase,
    DateTime CreatedAt,
    List<string> Images,
    bool IsMine,
    string? VariantName = null,
    int HelpfulCount = 0,
    int NotHelpfulCount = 0,
    /// <summary>Голос поточного користувача: true - "Корисно", false - "Ні", null - не голосував.</summary>
    bool? MyVote = null);

/// <summary>
/// Distribution - кількість відгуків для кожної оцінки 1..5; DistributionPercent - те саме у відсотках.
/// WithPhotosCount / VerifiedCount - лічильники для фільтрів "З фото" і "Перевірені покупки".
/// </summary>
public record RatingSummaryDto(double Average, int Count, Dictionary<int, int> Distribution,
    Dictionary<int, int>? DistributionPercent = null, int WithPhotosCount = 0, int VerifiedCount = 0);

public record ReviewVoteRequest(bool IsHelpful);
public record ReviewVoteResultDto(Guid ReviewId, int HelpfulCount, int NotHelpfulCount, bool? MyVote);
public record ReviewListDto(RatingSummaryDto Summary, PaginatedList<ReviewDto> Reviews);
public record ReviewEligibilityDto(bool CanReview, bool AlreadyReviewed, bool HasPurchased);

public record ComplaintRequest([Required, StringLength(1000, MinimumLength = 5)] string Reason);

public record QuestionRequest([Required, StringLength(2000, MinimumLength = 3)] string Text);

public record AnswerDto(Guid Id, string AuthorName, string AnswerText, bool IsSellerAnswer, DateTime CreatedAt);
public record QuestionDto(Guid Id, Guid ProductId, string AuthorName, string QuestionText, DateTime CreatedAt, List<AnswerDto> Answers);
