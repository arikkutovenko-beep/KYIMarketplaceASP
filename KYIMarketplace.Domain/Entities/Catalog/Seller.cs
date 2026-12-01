using KYIMarketplace.Domain.Common;

namespace KYIMarketplace.Domain.Entities.Catalog;

public class Seller : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? LogoUrl { get; set; }
    public double Rating { get; set; }
    public bool IsOfficialPlatform { get; set; }
}