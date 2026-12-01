using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Entities.Users;

namespace KYIMarketplace.Domain.Entities.Orders;

public class Cart : BaseEntity
{
    public Guid? UserId { get; set; }
    public ApplicationUser? User { get; set; }
    public string? AnonymousId { get; set; }

    public ICollection<CartItem> Items { get; set; } = new List<CartItem>();
}