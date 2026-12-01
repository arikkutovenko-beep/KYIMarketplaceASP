using KYIMarketplace.Domain.Common;

namespace KYIMarketplace.Domain.Entities.Users;

public class UserAddress : BaseEntity
{
    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public string CityRef { get; set; } = string.Empty;
    public string CityName { get; set; } = string.Empty;
    public string WarehouseRef { get; set; } = string.Empty;
    public string WarehouseDescription { get; set; } = string.Empty;
    public string? StreetAddress { get; set; }
    public bool IsDefault { get; set; }
}