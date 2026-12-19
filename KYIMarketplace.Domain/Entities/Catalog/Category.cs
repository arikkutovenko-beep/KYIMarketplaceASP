using KYIMarketplace.Domain.Common;

namespace KYIMarketplace.Domain.Entities.Catalog;

public class Category : BaseEntity
{
    public string NameUk { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string? IconUrl { get; set; }
    /// <summary>Велике фото для блоку "Популярні категорії".</summary>
    public string? ImageUrl { get; set; }
    /// <summary>Показувати в блоці "Популярні категорії" на головній.</summary>
    public bool IsPopular { get; set; }
    public int DisplayOrder { get; set; }

    public Guid? ParentCategoryId { get; set; }
    public Category? ParentCategory { get; set; }

    public ICollection<Category> SubCategories { get; set; } = new List<Category>();
    public ICollection<Product> Products { get; set; } = new List<Product>();
    public ICollection<AttributeDefinition> Attributes { get; set; } = new List<AttributeDefinition>();
}