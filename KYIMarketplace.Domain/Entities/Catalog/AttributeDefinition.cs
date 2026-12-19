using KYIMarketplace.Domain.Common;

namespace KYIMarketplace.Domain.Entities.Catalog;

public class AttributeDefinition : BaseEntity
{
    public string NameUk { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string? UnitUk { get; set; }
    public string? UnitEn { get; set; }
    public bool IsFilterable { get; set; } = true;
    /// <summary>Характеристика-колір: фільтр показується кольоровими квадратами.</summary>
    public bool IsColor { get; set; }

    public Guid CategoryId { get; set; }
    public Category Category { get; set; } = null!;
}