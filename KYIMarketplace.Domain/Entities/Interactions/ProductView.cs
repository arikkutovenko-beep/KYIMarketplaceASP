using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Entities.Catalog;
using KYIMarketplace.Domain.Entities.Users;

namespace KYIMarketplace.Domain.Entities.Interactions;

/// <summary>Переглянутий товар: блок "Нещодавно переглянуті" та основа персональних рекомендацій.</summary>
public class ProductView : BaseEntity
{
    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public DateTime ViewedAt { get; set; } = DateTime.UtcNow;
}
