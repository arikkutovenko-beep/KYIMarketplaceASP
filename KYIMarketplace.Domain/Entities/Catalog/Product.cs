using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Entities.Interactions;

namespace KYIMarketplace.Domain.Entities.Catalog;

public class Product : BaseEntity
{
    public string NameUk { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    /// <summary>Короткий підпис на картці, наприклад "ANC / 40 год роботи".</summary>
    public string? ShortDescriptionUk { get; set; }
    public string? ShortDescriptionEn { get; set; }
    public string DescriptionUk { get; set; } = string.Empty;
    public string DescriptionEn { get; set; } = string.Empty;

    public Guid CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    public Guid BrandId { get; set; }
    public Brand Brand { get; set; } = null!;

    public Guid SellerId { get; set; }
    public Seller Seller { get; set; } = null!;

    public double AverageRating { get; set; }
    public int ReviewsCount { get; set; }
    public int SalesCount { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<ProductVariant> Variants { get; set; } = new List<ProductVariant>();
    public ICollection<ProductAttributeValue> AttributeValues { get; set; } = new List<ProductAttributeValue>();
    public ICollection<Review> Reviews { get; set; } = new List<Review>();
    public ICollection<ProductQuestion> Questions { get; set; } = new List<ProductQuestion>();
}