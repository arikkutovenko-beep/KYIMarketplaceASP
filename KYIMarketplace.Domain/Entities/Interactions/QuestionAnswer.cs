using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Entities.Users;
using KYIMarketplace.Domain.Enums;

namespace KYIMarketplace.Domain.Entities.Interactions;

public class QuestionAnswer : BaseEntity
{
    public Guid QuestionId { get; set; }
    public ProductQuestion Question { get; set; } = null!;

    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public string AnswerText { get; set; } = string.Empty;
    public bool IsSellerAnswer { get; set; }
    public ModerationStatus Status { get; set; } = ModerationStatus.Pending;
}