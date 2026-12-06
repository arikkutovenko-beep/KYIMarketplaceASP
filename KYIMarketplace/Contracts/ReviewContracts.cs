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
    bool IsMine);

public record RatingSummaryDto(double Average, int Count, Dictionary<int, int> Distribution);
public record ReviewListDto(RatingSummaryDto Summary, PaginatedList<ReviewDto> Reviews);
public record ReviewEligibilityDto(bool CanReview, bool AlreadyReviewed, bool HasPurchased);

public record ComplaintRequest([Required, StringLength(1000, MinimumLength = 5)] string Reason);

public record QuestionRequest([Required, StringLength(2000, MinimumLength = 3)] string Text);

public record AnswerDto(Guid Id, string AuthorName, string AnswerText, bool IsSellerAnswer, DateTime CreatedAt);
public record QuestionDto(Guid Id, Guid ProductId, string AuthorName, string QuestionText, DateTime CreatedAt, List<AnswerDto> Answers);
