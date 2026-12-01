using KYIMarketplace.Domain.Common;

namespace KYIMarketplace.Domain.Entities.Interactions;

public class ReviewImage : BaseEntity
{
    public Guid ReviewId { get; set; }
    public Review Review { get; set; } = null!;
    public string Url { get; set; } = string.Empty;
}