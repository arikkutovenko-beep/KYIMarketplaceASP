using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Entities.Users;

namespace KYIMarketplace.Domain.Entities.Interactions;

/// <summary>Голос користувача "Корисно? Так / Ні" за відгук (один голос на відгук).</summary>
public class ReviewVote : BaseEntity
{
    public Guid ReviewId { get; set; }
    public Review Review { get; set; } = null!;

    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public bool IsHelpful { get; set; }
}
