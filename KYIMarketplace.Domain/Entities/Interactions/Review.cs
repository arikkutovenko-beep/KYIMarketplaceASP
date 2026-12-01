using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Entities.Catalog;
using KYIMarketplace.Domain.Entities.Users;
using KYIMarketplace.Domain.Enums;

namespace KYIMarketplace.Domain.Entities.Interactions;

public class Review : BaseEntity
{
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public int Rating { get; set; }
    public string Comment { get; set; } = string.Empty;
    public string? Pros { get; set; }
    public string? Cons { get; set; }

    public bool IsVerifiedPurchase { get; set; }
    public ModerationStatus Status { get; set; } = ModerationStatus.Pending;

    public ICollection<ReviewImage> Images { get; set; } = new List<ReviewImage>();
}