using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Entities.Users;
using KYIMarketplace.Domain.Enums;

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

    // Модерація магазину: продавати можна лише після схвалення адміністратором
    public SellerStatus Status { get; set; } = SellerStatus.Pending;
    /// <summary>Коментар адміністратора: причина відхилення або блокування.</summary>
    public string? StatusReason { get; set; }
    public DateTime? StatusChangedAt { get; set; }

    public ICollection<Product> Products { get; set; } = new List<Product>();
}
