using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Entities.Users;

namespace KYIMarketplace.Domain.Entities.Catalog;

public class Seller : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? LogoUrl { get; set; }
    public double Rating { get; set; }
    public bool IsOfficialPlatform { get; set; }

    // НОВЕ: зв'язок профілю продавця з акаунтом користувача (null для "офіційного" продавця платформи)
    public Guid? UserId { get; set; }
    public ApplicationUser? User { get; set; }
}
