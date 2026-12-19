using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Entities.Catalog;
using KYIMarketplace.Domain.Entities.Users;

namespace KYIMarketplace.Domain.Entities.Orders;

/// <summary>Товар, відкладений з кошика "на потім" (для гостя зберігається в Redis).</summary>
public class SavedCartItem : BaseEntity
{
    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public Guid ProductVariantId { get; set; }
    public ProductVariant ProductVariant { get; set; } = null!;

    public int Quantity { get; set; }
}
