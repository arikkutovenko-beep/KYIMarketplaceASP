namespace KYIMarketplace.Contracts;

public record BreadcrumbDto(Guid Id, string NameUk, string NameEn, string Slug);

public record CategoryNode(Guid Id, Guid? ParentId, string NameUk, string NameEn, string Slug, string? IconUrl, int DisplayOrder);

public record CategoryDto(Guid Id, string NameUk, string NameEn, string Slug, string? IconUrl, int DisplayOrder, List<CategoryDto> Children);

public record AttributeDefinitionDto(Guid Id, string NameUk, string NameEn, string? UnitUk, string? UnitEn, bool IsFilterable);

public record CategoryDetailsDto(
    Guid Id,
    string NameUk,
    string NameEn,
    string Slug,
    string? IconUrl,
    Guid? ParentId,
    List<BreadcrumbDto> Breadcrumbs,
    List<CategoryDto> Children,
    List<AttributeDefinitionDto> Attributes);

public record BrandDto(Guid Id, string Name, string Slug, string? LogoUrl);

public record BrandRequest([Required, StringLength(150)] string Name, [StringLength(1000)] string? LogoUrl);

public record ImageDto(Guid Id, string Url, bool IsMain, int SortOrder);

public record VariantDto(
    Guid Id,
    string Sku,
    string VariantNameUk,
    string VariantNameEn,
    decimal Price,
    decimal? OldPrice,
    int StockQuantity,
    bool IsDefault,
    List<ImageDto> Images)
{
    public bool InStock => StockQuantity > 0;
}

public record ProductAttributeDto(
    Guid AttributeDefinitionId,
    string NameUk,
    string NameEn,
    string? UnitUk,
    string? UnitEn,
    string ValueUk,
    string ValueEn);

public record ProductListItemDto(
    Guid Id,
    string Slug,
    string NameUk,
    string NameEn,
    string? ImageUrl,
    decimal Price,
    decimal? OldPrice,
    bool InStock,
    double AverageRating,
    int ReviewsCount,
    string BrandName,
    Guid SellerId,
    string SellerName,
    DateTime CreatedAt)
{
    public int? DiscountPercent =>
        OldPrice.HasValue && OldPrice.Value > Price && OldPrice.Value > 0
            ? (int)Math.Round((1 - Price / OldPrice.Value) * 100)
            : null;
}

public record ProductDetailsDto(
    Guid Id,
    string Slug,
    string NameUk,
    string NameEn,
    string DescriptionUk,
    string DescriptionEn,
    double AverageRating,
    int ReviewsCount,
    int SalesCount,
    BrandDto Brand,
    SellerInfoDto Seller,
    List<BreadcrumbDto> Breadcrumbs,
    List<VariantDto> Variants,
    List<ProductAttributeDto> Attributes,
    int QuestionsCount = 0);

public class ProductListQuery
{
    public string? Q { get; set; }
    public Guid? CategoryId { get; set; }
    public string? CategorySlug { get; set; }
    public List<Guid>? BrandIds { get; set; }
    public List<Guid>? SellerIds { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public bool? InStock { get; set; }
    public bool? OnSale { get; set; }

    /// <summary>Мінімальний середній рейтинг (1..5), наприклад 4 - "4★ і вище".</summary>
    public double? MinRating { get; set; }

    /// <summary>Фільтри за характеристиками у форматі "{attributeDefinitionId}:{value}", можна повторювати.</summary>
    public List<string>? Attr { get; set; }

    /// <summary>price_asc | price_desc | newest | rating | popular</summary>
    public string? Sort { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 24;
}

public record CachedProductPage(List<ProductListItemDto> Items, int Total);

public record SuggestProductDto(Guid Id, string Slug, string NameUk, string NameEn, string? ImageUrl, decimal Price);
public record SuggestResponse(List<SuggestProductDto> Products, List<BreadcrumbDto> Categories);

public record FacetDto(Guid Id, string Name, int Count);
public record AttributeValueFacetDto(string ValueUk, string ValueEn, int Count);
public record AttributeFacetDto(Guid Id, string NameUk, string NameEn, string? UnitUk, string? UnitEn, List<AttributeValueFacetDto> Values);
public record CategoryFacetDto(Guid Id, string Slug, string NameUk, string NameEn, int Count);
public record RatingFacetDto(int MinRating, int Count);

/// <summary>
/// Categories - категорії, в яких знайдено товари (з кількістю); Ratings - скільки товарів з рейтингом "N★ і вище";
/// TotalCount - скільки всього товарів знайдено без урахування фільтрів.
/// </summary>
public record ProductFiltersDto(decimal? MinPrice, decimal? MaxPrice, List<FacetDto> Brands, List<FacetDto> Sellers, List<AttributeFacetDto> Attributes,
    List<CategoryFacetDto>? Categories = null, List<RatingFacetDto>? Ratings = null, int TotalCount = 0);

public record BannerDto(Guid Id, string TitleUk, string TitleEn, string ImageUrl, string TargetUrl, int SortOrder, bool IsActive);
