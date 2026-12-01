using KYIMarketplace.Domain.Common;

namespace KYIMarketplace.Domain.Entities.Catalog;

public class ProductVariant : BaseEntity
{
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public string Sku { get; set; } = string.Empty;
    public string VariantNameUk { get; set; } = string.Empty;
    public string VariantNameEn { get; set; } = string.Empty;

    public decimal Price { get; set; }
    public decimal? OldPrice { get; set; }
    public int StockQuantity { get; set; }
    public bool IsDefault { get; set; }

    public ICollection<ProductImage> Images { get; set; } = new List<ProductImage>();
}