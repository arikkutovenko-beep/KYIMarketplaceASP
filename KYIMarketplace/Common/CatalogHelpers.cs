namespace KYIMarketplace.Common;

/// <summary>Відповідність назви кольору (англійською) і HEX - для квадратиків у фільтрі "Finish / Колір".</summary>
public static class ColorPalette
{
    private static readonly Dictionary<string, string> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Silver"] = "#C9CBCC", ["Liquid silver"] = "#C9CBCC", ["Chrome"] = "#D5D8DA", ["Black"] = "#141613", ["White"] = "#FFFFFF",
        ["Lime"] = "#C6FF33", ["Grey"] = "#8C908C", ["Gray"] = "#8C908C", ["Graphite"] = "#4A4D4A", ["Red"] = "#C8402F",
        ["Blue"] = "#3B6FD4", ["Green"] = "#5E7A3A", ["Beige"] = "#E3D9C6", ["Brown"] = "#7A5236", ["Pink"] = "#E7B7BB",
        ["Purple"] = "#8E7BB5", ["Yellow"] = "#F0C93A", ["Orange"] = "#D97D32", ["Gold"] = "#C9A55A",
        ["Terracotta"] = "#B55A30", ["Burgundy"] = "#5E1826", ["Amber"] = "#B9691C", ["Dark green"] = "#2F5220", ["Light blue"] = "#86A9CF"
    };

    public static string? HexOf(string valueEn)
    {
        var value = valueEn.Trim();
        // "#RRGGBB" можна задати прямо як значення характеристики
        if (value.Length == 7 && value[0] == '#' && value.Skip(1).All(char.IsAsciiHexDigit)) return value.ToUpperInvariant();
        return Map.GetValueOrDefault(value);
    }
}

public static class PriceHistogram
{
    private const int Buckets = 20;

    public static List<PriceBucketDto> Build(IReadOnlyCollection<decimal> prices)
    {
        if (prices.Count == 0) return new List<PriceBucketDto>();

        var min = prices.Min();
        var max = prices.Max();
        if (min == max) return new List<PriceBucketDto> { new(min, max, prices.Count) };

        var step = (max - min) / Buckets;
        var counts = new int[Buckets];
        foreach (var price in prices) counts[Math.Min((int)((price - min) / step), Buckets - 1)]++;

        return counts.Select((count, i) => new PriceBucketDto(
            Math.Round(min + step * i, 2),
            i == Buckets - 1 ? max : Math.Round(min + step * (i + 1), 2),
            count)).ToList();
    }
}

public static class Recommendations
{
    /// <summary>
    /// Найпопулярніші наявні товари з указаних категорій, без товарів exclude.
    /// Якщо не вистачило - доповнюємо хітами продажів.
    /// </summary>
    public static async Task<List<ProductListItemDto>> BuildAsync(
        IApplicationDbContext db, IReadOnlyCollection<Guid> categoryIds, IReadOnlyCollection<Guid> exclude, int take, CancellationToken ct)
    {
        var baseQ = db.Products.AsNoTracking().Visible()
            .Where(p => !exclude.Contains(p.Id) && p.Variants.Any(v => v.StockQuantity > 0));

        var result = categoryIds.Count == 0
            ? new List<ProductListItemDto>()
            : await baseQ.Where(p => categoryIds.Contains(p.CategoryId))
                .OrderByDescending(p => p.SalesCount).ThenBy(p => p.Id)
                .Take(take).Select(ProductProjections.ListItem).ToListAsync(ct);

        if (result.Count < take)
        {
            var have = result.Select(p => p.Id).ToList();
            result.AddRange(await baseQ.Where(p => !have.Contains(p.Id))
                .OrderByDescending(p => p.SalesCount).ThenBy(p => p.Id)
                .Take(take - result.Count).Select(ProductProjections.ListItem).ToListAsync(ct));
        }

        return result;
    }

    /// <summary>Товари, що цікавили користувача (переглянуті, у списку бажань), і куплені.</summary>
    public static async Task<(List<Guid> Interested, List<Guid> Purchased)> SignalsAsync(IApplicationDbContext db, Guid userId, CancellationToken ct)
    {
        var viewed = await db.ProductViews.AsNoTracking().Where(v => v.UserId == userId)
            .OrderByDescending(v => v.ViewedAt).Take(20).Select(v => v.ProductId).ToListAsync(ct);
        var wished = await db.WishlistItems.AsNoTracking().Where(w => w.UserId == userId)
            .OrderByDescending(w => w.CreatedAt).Take(20).Select(w => w.ProductId).ToListAsync(ct);
        var purchased = await db.OrderItems.AsNoTracking()
            .Where(i => i.Order.UserId == userId && i.Order.Status != OrderStatus.Cancelled)
            .Select(i => i.ProductVariant.ProductId).Distinct().Take(100).ToListAsync(ct);

        return (viewed.Concat(wished).Distinct().ToList(), purchased);
    }
}

/// <summary>Ціни кошика, спільні для підсумку кошика та оформлення.</summary>
public static class CartPricing
{
    private const decimal DefaultGiftWrapPrice = 250m;

    public static decimal GiftWrapPrice(IConfiguration cfg) =>
        Math.Max(0m, cfg.GetValue("Cart:GiftWrapPrice", DefaultGiftWrapPrice));
}
