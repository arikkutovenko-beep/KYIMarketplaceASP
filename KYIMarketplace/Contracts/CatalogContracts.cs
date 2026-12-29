namespace KYIMarketplace.Contracts;

public record BreadcrumbDto(Guid Id, string NameUk, string NameEn, string Slug);

public record CategoryNode(Guid Id, Guid? ParentId, string NameUk, string NameEn, string Slug, string? IconUrl, int DisplayOrder, string? ImageUrl, bool IsPopular);

public record CategoryDto(Guid Id, string NameUk, string NameEn, string Slug, string? IconUrl, int DisplayOrder, List<CategoryDto> Children, string? ImageUrl, bool IsPopular);

public record AttributeDefinitionDto(Guid Id, string NameUk, string NameEn, string? UnitUk, string? UnitEn, bool IsFilterable, bool IsColor);

public record CategoryDetailsDto(
    Guid Id,
    string NameUk,
    string NameEn,
    string Slug,
    string? IconUrl,
    Guid? ParentId,
    List<BreadcrumbDto> Breadcrumbs,
    List<CategoryDto> Children,
    List<AttributeDefinitionDto> Attributes,
    string? ImageUrl);

public record BrandDto(Guid Id, string Name, string Slug, string? LogoUrl, bool IsFeatured);

public record BrandRequest([Required, StringLength(150)] string Name, [StringLength(1000)] string? LogoUrl, bool? IsFeatured = null);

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

/// <summary>
/// Картка товару в списках. Price/OldPrice/StockQuantity належать варіанту DefaultVariantId
/// (найдешевший з наявних) - саме його додає кнопка "Add to cart": POST /cart/items { variantId, quantity }.
/// </summary>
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
    DateTime CreatedAt,
    Guid CategoryId,
    Guid? DefaultVariantId,
    int StockQuantity,
    int SalesCount,
    string? ShortDescriptionUk,
    string? ShortDescriptionEn)
{
    private const int NewDays = 30;
    private const int BestsellerSales = 50;
    private const int LowStockLimit = 5;

    /// <summary>Позначки для картки: BESTSELLER, NEW, SALE, LOW_STOCK ("Only 3 left" - число в StockQuantity).</summary>
    public List<string> Badges
    {
        get
        {
            var badges = new List<string>();
            if (SalesCount >= BestsellerSales) badges.Add("BESTSELLER");
            if (CreatedAt > DateTime.UtcNow.AddDays(-NewDays)) badges.Add("NEW");
            if (DiscountPercent != null) badges.Add("SALE");
            if (StockQuantity is > 0 and <= LowStockLimit) badges.Add("LOW_STOCK");
            return badges;
        }
    }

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
    int QuestionsCount,
    string? ShortDescriptionUk,
    string? ShortDescriptionEn);

public class ProductListQuery
{
    public string? Q { get; set; }
    public Guid? CategoryId { get; set; }
    public string? CategorySlug { get; set; }
    /// <summary>Фільтр "Категорія" з кількома галочками (разом з підкатегоріями). Діє всередині CategoryId/CategorySlug.</summary>
    public List<Guid>? CategoryIds { get; set; }
    public List<Guid>? BrandIds { get; set; }
    /// <summary>Те саме, що BrandIds, але за slug бренду (зручно для посилань).</summary>
    public List<string>? BrandSlugs { get; set; }
    public List<Guid>? SellerIds { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public bool? InStock { get; set; }
    public bool? OnSale { get; set; }
    /// <summary>Лише товари, ціна яких сама досягає порогу безкоштовної доставки.</summary>
    public bool? FreeDelivery { get; set; }

    /// <summary>Мінімальний середній рейтинг (1..5), наприклад 4 - "4★ і вище".</summary>
    public double? MinRating { get; set; }

    /// <summary>Фільтри за характеристиками у форматі "{attributeDefinitionId}:{value}", можна повторювати.</summary>
    public List<string>? Attr { get; set; }

    /// <summary>Кольори (ValueEn). На відміну від Attr, діє одразу на всі розділи каталогу.</summary>
    public List<string>? Colors { get; set; }

    /// <summary>price_asc | price_desc | newest | rating | popular</summary>
    public string? Sort { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 24;
}

public record CachedProductPage(List<ProductListItemDto> Items, int Total);

public record SuggestProductDto(Guid Id, string Slug, string NameUk, string NameEn, string? ImageUrl, decimal Price);
public record SuggestResponse(List<SuggestProductDto> Products, List<BreadcrumbDto> Categories);

/// <summary>Slug є лише в брендів - для посилань виду /catalog?brand=voxo.</summary>
public record FacetDto(Guid Id, string Name, int Count, string? Slug = null);
/// <summary>ColorHex - колір квадратика для характеристик-кольорів (null, якщо колір невідомий).</summary>
public record AttributeValueFacetDto(string ValueUk, string ValueEn, int Count, string? ColorHex);
public record AttributeFacetDto(Guid Id, string NameUk, string NameEn, string? UnitUk, string? UnitEn, List<AttributeValueFacetDto> Values, bool IsColor);

/// <summary>Стовпчик гістограми цін: From включно, To не включно (в останньому - включно).</summary>
public record PriceBucketDto(decimal From, decimal To, int Count);
public record CategoryFacetDto(Guid Id, string Slug, string NameUk, string NameEn, int Count);
public record RatingFacetDto(int MinRating, int Count);

/// <summary>
/// Categories - категорії, в яких знайдено товари (з кількістю); Ratings - скільки товарів з рейтингом "N★ і вище";
/// TotalCount - скільки всього товарів знайдено без урахування фільтрів.
/// </summary>
public record ProductFiltersDto(decimal? MinPrice, decimal? MaxPrice, List<FacetDto> Brands, List<FacetDto> Sellers, List<AttributeFacetDto> Attributes,
    List<CategoryFacetDto>? Categories = null, List<RatingFacetDto>? Ratings = null, int TotalCount = 0, List<PriceBucketDto>? PriceHistogram = null,
    List<AttributeValueFacetDto>? Colors = null);

public record RelatedSearchDto(string TextUk, string TextEn);

/// <summary>Порівняння: Values[i] відповідає Products[i]; null - у товару немає такої характеристики.</summary>
public record CompareValueDto(string ValueUk, string ValueEn);
public record CompareRowDto(string NameUk, string NameEn, string? UnitUk, string? UnitEn, bool IsDifferent, List<CompareValueDto?> Values);
public record CompareResponse(List<ProductListItemDto> Products, List<CompareRowDto> Attributes);

public record BannerDto(Guid Id, string TitleUk, string TitleEn, string ImageUrl, string TargetUrl, int SortOrder, bool IsActive,
    BannerPlacement Placement, string? SubtitleUk, string? SubtitleEn, string? ButtonTextUk, string? ButtonTextEn);
