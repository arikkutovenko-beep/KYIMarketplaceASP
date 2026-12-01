using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Entities.Catalog;
using KYIMarketplace.Domain.Entities.Users;
using KYIMarketplace.Domain.Enums;

namespace KYIMarketplace.Domain.Entities.Interactions;

public class ProductQuestion : BaseEntity
{
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public string QuestionText { get; set; } = string.Empty;
    public ModerationStatus Status { get; set; } = ModerationStatus.Pending;

    public ICollection<QuestionAnswer> Answers { get; set; } = new List<QuestionAnswer>();
}