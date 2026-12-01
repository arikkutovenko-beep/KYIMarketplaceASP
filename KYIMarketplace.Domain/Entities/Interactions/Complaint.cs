using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Entities.Users;
using KYIMarketplace.Domain.Enums;

namespace KYIMarketplace.Domain.Entities.Interactions;

public class Complaint : BaseEntity
{
    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public Guid? ReviewId { get; set; }
    public Review? Review { get; set; }

    public Guid? QuestionId { get; set; }
    public ProductQuestion? Question { get; set; }

    public string Reason { get; set; } = string.Empty;
    public ModerationStatus Status { get; set; } = ModerationStatus.Pending;
}