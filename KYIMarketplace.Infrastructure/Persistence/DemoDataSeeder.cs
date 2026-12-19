using System.Text;
using KYIMarketplace.Application.Common.Interfaces;
using KYIMarketplace.Domain.Entities.Catalog;
using KYIMarketplace.Domain.Entities.Content;
using KYIMarketplace.Domain.Entities.Interactions;
using KYIMarketplace.Domain.Entities.Orders;
using KYIMarketplace.Domain.Entities.Users;
using KYIMarketplace.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace KYIMarketplace.Infrastructure.Persistence;

/// <summary>
/// Демо-каталог для показу сайту: категорії, бренди, товари, відгуки, банери, промокод KYI10.
/// Вмикається налаштуванням Seed:DemoData і спрацьовує лише тоді, коли в базі ще немає жодної категорії й товару.
/// </summary>
public class DemoDataSeeder
{
    private readonly ApplicationDbContext _db;
    private readonly IFileStorageService _storage;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DemoDataSeeder> _logger;

    public DemoDataSeeder(ApplicationDbContext db, IFileStorageService storage, IConfiguration configuration, ILogger<DemoDataSeeder> logger)
    {
        _db = db;
        _storage = storage;
        _configuration = configuration;
        _logger = logger;
    }

    private sealed record Item(string Category, string Brand, string NameUk, string NameEn, string ShortUk, string ShortEn, string Shape,
        decimal Price, decimal? OldPrice, int Stock, int Sales, int AgeDays, int Stars, string Seller, string[] Colors, (string Attr, string Uk, string En)[] Attrs);

    private const string Kyi = "KYI Marketplace";
    private const string Home = "Nova Home Store";
    private const string Style = "Urban Style";

    // slug, батько, назви, фігура для фото
    private static readonly (string Slug, string? Parent, string Uk, string En, string Shape)[] CategorySeeds =
    {
        ("technology", null, "Техніка", "Technology", "camera"),
        ("fashion", null, "Мода", "Fashion", "bag"),
        ("home-living", null, "Дім і затишок", "Home & Living", "lamp"),
        ("beauty", null, "Краса", "Beauty", "bottle"),
        ("sport", null, "Спорт", "Sport", "dumbbell"),
        ("hobby-creative", null, "Хобі та творчість", "Hobby & Creative", "palette"),
        ("headphones", "technology", "Навушники", "Headphones", "headphones"),
        ("earbuds", "technology", "Бездротові вкладиші", "Earbuds", "earbuds"),
        ("speakers", "technology", "Колонки", "Speakers", "speaker"),
        ("microphones", "technology", "Мікрофони", "Microphones", "microphone"),
        ("wearables", "technology", "Розумні годинники", "Wearables", "watch"),
        ("cameras", "technology", "Фотокамери", "Cameras", "camera"),
        ("accessories", "technology", "Аксесуари", "Accessories", "case"),
        ("bags", "fashion", "Сумки", "Bags", "bag"),
        ("eyewear", "fashion", "Окуляри", "Eyewear", "glasses"),
        ("shoes", "fashion", "Взуття", "Shoes", "sneaker"),
        ("outerwear", "fashion", "Верхній одяг", "Outerwear", "jacket"),
        ("lighting", "home-living", "Освітлення", "Lighting", "lamp"),
        ("decor", "home-living", "Декор", "Decor", "vase"),
        ("furniture", "home-living", "Меблі", "Furniture", "chair"),
        ("kitchen", "home-living", "Кухня", "Kitchen", "mug"),
        ("skincare", "beauty", "Догляд за шкірою", "Skincare", "jar"),
        ("makeup", "beauty", "Макіяж", "Makeup", "lipstick"),
        ("fitness", "sport", "Фітнес", "Fitness", "dumbbell"),
        ("outdoor", "sport", "Активний відпочинок", "Outdoor", "flask"),
        ("music", "hobby-creative", "Музика", "Music", "turntable"),
        ("art", "hobby-creative", "Малювання", "Art supplies", "palette")
    };

    private static readonly (string Name, bool Featured)[] BrandSeeds =
    {
        ("Sony", true), ("Apple", true), ("Samsung", true), ("Dyson", true), ("MUJI", true), ("Canon", true), ("IKEA", true), ("Nike", true),
        ("VOXO", false), ("NOVA", false), ("HALO", false), ("KŌAN", false), ("FERRO", false), ("Bloom", false), ("K-Series", false), ("RAY", false)
    };

    private static readonly Dictionary<string, (string Uk, string En, string Tone)> Colors = new()
    {
        ["silver"] = ("Срібний", "Silver", "silver"), ["black"] = ("Чорний", "Black", "black"), ["white"] = ("Білий", "White", "white"),
        ["beige"] = ("Бежевий", "Beige", "beige"), ["brown"] = ("Коричневий", "Brown", "brown"), ["pink"] = ("Рожевий", "Pink", "pink"),
        ["green"] = ("Зелений", "Green", "green"), ["orange"] = ("Помаранчевий", "Orange", "orange"), ["red"] = ("Червоний", "Red", "red"), ["grey"] = ("Сірий", "Grey", "grey")
    };

    private static (string, string, string)[] Audio(string hours) => new[] { ("wireless", "Бездротове", "Wireless"), ("battery", hours, hours) };
    private static (string, string, string)[] Made(string uk, string en) => new[] { ("material", uk, en) };
    private static (string, string, string)[] Volume(string ml) => new[] { ("volume", ml, ml) };

    private static readonly Item[] Items =
    {
        new("headphones", "VOXO", "Навушники A-7", "Headphones A-7", "ANC / 40 год роботи", "ANC / 40H battery", "headphones", 8260, null, 24, 420, 90, 5, Kyi, new[] { "silver", "black" }, Audio("40")),
        new("headphones", "VOXO", "Студійні навушники A-7 Studio", "A-7 Studio Headphones", "Дротові / Hi-Res", "Wired / Hi-Res", "headphones", 6640, null, 12, 64, 60, 5, Kyi, new[] { "black" }, new[] { ("wireless", "Дротове", "Wired") }),
        new("headphones", "Sony", "Навушники WH-1000XM5", "WH-1000XM5 Headphones", "ANC / 30 год роботи", "ANC / 30H battery", "headphones", 13990, 15990, 9, 180, 120, 5, Kyi, new[] { "black", "silver" }, Audio("30")),
        new("earbuds", "NOVA", "Вкладиші Pods Chrome", "Pods Chrome", "Бездротові / IPX5", "True wireless / IPX5", "earbuds", 5270, 6590, 40, 230, 45, 5, Kyi, new[] { "silver" }, Audio("24")),
        new("earbuds", "Samsung", "Вкладиші Galaxy Buds3", "Galaxy Buds3", "Бездротові / ANC", "True wireless / ANC", "earbuds", 6499, null, 18, 96, 20, 4, Kyi, new[] { "white", "silver" }, Audio("30")),
        new("speakers", "HALO", "Колонка Column S", "Column S", "Звук 360° / 24 год", "360° speaker / 24H", "speaker", 10330, null, 15, 88, 12, 5, Kyi, new[] { "silver", "black" }, Audio("24")),
        new("microphones", "FERRO", "Мікрофон MK-1", "MK-1 Mic", "Конденсаторний / USB-C", "Condenser / USB-C", "microphone", 7430, null, 11, 52, 8, 5, Kyi, new[] { "silver" }, new[] { ("wireless", "Дротове", "Wired") }),
        new("wearables", "KŌAN", "Годинник Pulse", "Pulse", "Аудіосинхронізація / пульс", "Audio-sync wearable", "watch", 13650, null, 3, 140, 70, 5, Kyi, new[] { "silver", "black" }, Audio("48")),
        new("wearables", "Apple", "Годинник Watch Series 10", "Watch Series 10", "GPS / 46 мм", "GPS / 46 mm", "watch", 18999, 20999, 14, 310, 80, 5, Kyi, new[] { "black", "silver" }, Audio("18")),
        new("cameras", "K-Series", "Цифрова камера K-100", "K-100 Digital Camera", "24 Мп / 4K", "24MP / 4K", "camera", 14480, null, 2, 75, 100, 5, Kyi, new[] { "silver" }, Array.Empty<(string, string, string)>()),
        new("cameras", "Canon", "Камера EOS R50", "EOS R50 Camera", "24,2 Мп / змінна оптика", "24.2MP / interchangeable lens", "camera", 31999, null, 6, 44, 15, 5, Kyi, new[] { "black", "white" }, Array.Empty<(string, string, string)>()),
        new("accessories", "VOXO", "Дорожній кейс A-7", "A-7 Travel Kit", "Для навушників / твердий", "Hard case for headphones", "case", 3690, null, 33, 58, 50, 4, Kyi, new[] { "grey", "black" }, Array.Empty<(string, string, string)>()),

        new("bags", "Bloom", "Сумка Bloom Bag", "Bloom Bag", "Натуральна шкіра", "Genuine leather", "bag", 5350, null, 16, 205, 65, 5, Style, new[] { "silver", "black", "brown" }, Made("Шкіра", "Leather")),
        new("eyewear", "RAY", "Окуляри Ray Sunglasses", "Ray Sunglasses", "UV400 / поляризація", "UV400 / polarised", "glasses", 4940, null, 21, 67, 18, 4, Style, new[] { "black", "silver" }, Made("Метал", "Metal")),
        new("shoes", "Nike", "Кросівки Air Max 90", "Air Max 90", "Щоденні / амортизація", "Everyday / cushioned", "sneaker", 6299, 7199, 27, 260, 75, 5, Style, new[] { "white", "black", "red" }, Made("Шкіра та текстиль", "Leather and textile")),
        new("outerwear", "MUJI", "Легка куртка", "Light Jacket", "Водовідштовхувальна", "Water-repellent", "jacket", 3990, null, 13, 35, 10, 4, Style, new[] { "beige", "black" }, Made("Бавовна", "Cotton")),

        new("lighting", "NOVA", "Настільна лампа Nova", "Nova Table Lamp", "Хром / E27", "Chrome / E27", "lamp", 3690, null, 19, 190, 95, 5, Home, new[] { "silver", "orange" }, Made("Метал", "Metal")),
        new("decor", "Bloom", "Ваза Wave", "Wave Vase", "Ручна робота / 28 см", "Handmade / 28 cm", "vase", 3280, null, 8, 71, 14, 5, Home, new[] { "silver", "white" }, Made("Кераміка", "Ceramic")),
        new("furniture", "IKEA", "Стілець Line", "Line Chair", "Хромована сталь", "Chromed steel", "chair", 4790, 5690, 10, 54, 110, 4, Home, new[] { "silver", "black" }, Made("Сталь", "Steel")),
        new("kitchen", "MUJI", "Кухоль Stone", "Stone Mug", "350 мл / кераміка", "350 ml / ceramic", "mug", 490, null, 80, 130, 40, 5, Home, new[] { "pink", "white", "grey" }, Made("Кераміка", "Ceramic")),

        new("skincare", "Bloom", "Крем для обличчя Daily", "Daily Face Cream", "Зволоження 24 год", "24H hydration", "jar", 890, null, 60, 150, 30, 5, Style, new[] { "white" }, Volume("50")),
        new("skincare", "Bloom", "Сироватка з вітаміном C", "Vitamin C Serum", "Сяйво та тонус", "Glow and tone", "bottle", 1150, 1390, 42, 98, 9, 4, Style, new[] { "orange" }, Volume("30")),
        new("makeup", "Bloom", "Помада Matte", "Matte Lipstick", "Стійка / матова", "Long-lasting / matte", "lipstick", 540, null, 70, 85, 22, 4, Style, new[] { "red", "pink" }, Volume("4")),

        new("fitness", "Nike", "Гантелі 2 × 5 кг", "Dumbbells 2 × 5 kg", "Пара / нековзні", "Pair / anti-slip", "dumbbell", 2190, null, 25, 77, 55, 5, Kyi, new[] { "silver", "black" }, Made("Сталь і гума", "Steel and rubber")),
        new("fitness", "Nike", "Килимок для йоги", "Yoga Mat", "6 мм / нековзний", "6 mm / anti-slip", "mat", 1290, null, 38, 112, 35, 5, Kyi, new[] { "green", "grey" }, Made("TPE", "TPE")),
        new("outdoor", "K-Series", "Термопляшка 750 мл", "Insulated Bottle 750 ml", "Тримає тепло 12 год", "Keeps warm for 12H", "flask", 990, 1290, 4, 124, 85, 5, Kyi, new[] { "silver", "green" }, Made("Сталь", "Steel")),

        new("music", "FERRO", "Програвач вінілу R-2", "R-2 Turntable", "33/45 об/хв / Bluetooth", "33/45 rpm / Bluetooth", "turntable", 9790, null, 7, 49, 11, 5, Kyi, new[] { "brown", "black" }, Made("Дерево та метал", "Wood and metal")),
        new("music", "K-Series", "Акустична гітара", "Acoustic Guitar", "4/4 / ялина", "4/4 / spruce", "guitar", 7290, null, 5, 28, 130, 4, Kyi, new[] { "orange" }, Made("Дерево", "Wood")),
        new("art", "MUJI", "Набір акварелі", "Watercolour Set", "24 кольори", "24 colours", "palette", 790, null, 55, 93, 28, 5, Kyi, new[] { "white" }, Made("Акварель", "Watercolour"))
    };

    private static readonly (int Rating, string Uk, string Pros, string? Cons)[] ReviewTexts =
    {
        (5, "Повністю відповідає опису, користуюся щодня й дуже подобається.", "Якість матеріалів, вигляд", null),
        (5, "Швидко приїхало, гарно запаковане. Рекомендую.", "Доставка, пакування", null),
        (4, "Хороша річ за свою ціну, є дрібні недоліки.", "Ціна", "Коротка інструкція"),
        (5, "Брали на подарунок - усі задоволені.", "Стильний вигляд", null),
        (4, "Загалом добре, очікування виправдались.", "Зручність", "Хотілося б більше кольорів")
    };

    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (!_configuration.GetValue("Seed:DemoData", false)) return;
        if (await _db.Categories.IgnoreQueryFilters().AnyAsync(ct) || await _db.Products.IgnoreQueryFilters().AnyAsync(ct)) return;

        try
        {
            await SeedCatalogAsync(ct);
            _logger.LogInformation("Demo catalogue created: {Count} products.", Items.Length);
        }
        catch (Exception ex)
        {
            // демо-дані не повинні заважати запуску сервера; усе зберігається однією транзакцією, тож половини каталогу не буде
            _db.ChangeTracker.Clear();
            _logger.LogError(ex, "Demo catalogue was not created.");
        }
    }

    private async Task SeedCatalogAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;

        // ---------- Категорії ----------
        var categories = new Dictionary<string, Category>();
        foreach (var (c, index) in CategorySeeds.Select((c, i) => (c, i)))
        {
            var category = new Category
            {
                Slug = c.Slug, NameUk = c.Uk, NameEn = c.En, DisplayOrder = index, IsPopular = c.Parent == null,
                ParentCategoryId = c.Parent == null ? null : categories[c.Parent].Id,
                ImageUrl = await UploadAsync(DemoArt.Product(c.Shape, "silver"), "categories", ct)
            };
            categories[c.Slug] = category;
            _db.Categories.Add(category);
        }

        // ---------- Характеристики (успадковуються підкатегоріями) ----------
        var attributes = new Dictionary<(string Root, string Key), AttributeDefinition>();
        void Define(string root, string key, string uk, string en, string? unitUk = null, string? unitEn = null, bool isColor = false)
        {
            var def = new AttributeDefinition { CategoryId = categories[root].Id, NameUk = uk, NameEn = en, UnitUk = unitUk, UnitEn = unitEn, IsColor = isColor };
            attributes[(root, key)] = def;
            _db.AttributeDefinitions.Add(def);
        }

        foreach (var root in CategorySeeds.Where(c => c.Parent == null).Select(c => c.Slug))
        {
            Define(root, "color", "Колір", "Finish", isColor: true);
            if (root == "technology")
            {
                Define(root, "wireless", "Підключення", "Connection");
                Define(root, "battery", "Час роботи", "Battery life", "год", "h");
            }
            else if (root == "beauty") Define(root, "volume", "Об'єм", "Volume", "мл", "ml");
            else Define(root, "material", "Матеріал", "Material");
        }

        // ---------- Бренди та магазини ----------
        // бренди могли бути додані раніше - не створюємо дублікатів
        var brands = (await _db.Brands.ToListAsync(ct)).GroupBy(b => b.Name).ToDictionary(g => g.Key, g => g.First());
        foreach (var (name, featured) in BrandSeeds)
        {
            if (brands.ContainsKey(name)) continue;
            var brand = new Brand { Name = name, Slug = name.ToLowerInvariant().Replace("ō", "o"), IsFeatured = featured };
            brands[name] = brand;
            _db.Brands.Add(brand);
        }

        var sellers = new Dictionary<string, Seller> { [Kyi] = await _db.Sellers.FirstAsync(s => s.IsOfficialPlatform, ct) };
        foreach (var (name, description) in new[] { (Home, "Речі для дому: світло, декор, меблі."), (Style, "Одяг, аксесуари та догляд.") })
        {
            var seller = new Seller { Name = name, Description = description, Status = SellerStatus.Approved, StatusChangedAt = now };
            sellers[name] = seller;
            _db.Sellers.Add(seller);
        }

        // ---------- Автори відгуків (без пароля - увійти під ними неможливо) ----------
        var authors = new[] { ("Олена", "К."), ("Андрій", "М."), ("Марія", "Т."), ("Ігор", "С."), ("Софія", "Л.") }
            .Select((n, i) => new ApplicationUser { Email = $"demo.reviewer{i + 1}@example.com", EmailConfirmed = true, FirstName = n.Item1, LastName = n.Item2 })
            .ToList();
        _db.Users.AddRange(authors);

        // ---------- Товари ----------
        var ratingsBySeller = new Dictionary<string, List<int>>();
        foreach (var (item, index) in Items.Select((x, i) => (x, i)))
        {
            var root = CategorySeeds.First(c => c.Slug == item.Category).Parent ?? item.Category;
            var isAudio = item.Category is "headphones" or "earbuds" or "speakers" or "microphones";
            var mainColor = Colors[item.Colors[0]];
            var created = now.AddDays(-item.AgeDays);

            var product = new Product
            {
                NameUk = item.NameUk, NameEn = item.NameEn,
                Slug = $"{item.Brand}-{item.NameEn}".ToLowerInvariant().Replace("ō", "o").Replace("×", "x").Replace(' ', '-').Replace("--", "-"),
                ShortDescriptionUk = item.ShortUk, ShortDescriptionEn = item.ShortEn,
                DescriptionUk = $"{item.NameUk} від {item.Brand}. {item.ShortUk}. Колір: {string.Join(", ", item.Colors.Select(c => Colors[c].Uk.ToLowerInvariant()))}."
                                + (isAudio ? " Розділ: аудіо." : ""),
                DescriptionEn = $"{item.NameEn} by {item.Brand}. {item.ShortEn}. Finish: {string.Join(", ", item.Colors.Select(c => Colors[c].En.ToLowerInvariant()))}."
                                + (isAudio ? " Section: audio." : ""),
                CategoryId = categories[item.Category].Id, BrandId = brands[item.Brand].Id, SellerId = sellers[item.Seller].Id,
                SalesCount = item.Sales, CreatedAt = created
            };

            foreach (var (colorKey, i) in item.Colors.Select((c, i) => (c, i)))
            {
                var color = Colors[colorKey];
                var variant = new ProductVariant
                {
                    Sku = $"KYI-{index + 1:000}-{color.En.ToUpperInvariant()}",
                    VariantNameUk = color.Uk, VariantNameEn = color.En,
                    Price = item.Price, OldPrice = item.OldPrice,
                    StockQuantity = item.Stock, IsDefault = i == 0, CreatedAt = created
                };
                variant.Images.Add(new ProductImage
                {
                    Url = await UploadAsync(DemoArt.Product(item.Shape, color.Tone), "products/demo", ct),
                    IsMain = i == 0, SortOrder = i
                });
                product.Variants.Add(variant);
            }

            product.AttributeValues.Add(new ProductAttributeValue { AttributeDefinitionId = attributes[(root, "color")].Id, ValueUk = mainColor.Uk, ValueEn = mainColor.En });
            foreach (var (key, uk, en) in item.Attrs)
                product.AttributeValues.Add(new ProductAttributeValue { AttributeDefinitionId = attributes[(root, key)].Id, ValueUk = uk, ValueEn = en });

            // 3-5 відгуків; рейтинг товару рахуємо з них, щоб цифри на картці збігалися зі сторінкою товару
            var texts = ReviewTexts.Skip(item.Stars == 5 ? 0 : 1).Take(3 + index % 2).ToList();
            foreach (var (text, i) in texts.Select((t, i) => (t, i)))
            {
                product.Reviews.Add(new Review
                {
                    UserId = authors[(index + i) % authors.Count].Id, Rating = text.Rating, Comment = text.Uk, Pros = text.Pros, Cons = text.Cons,
                    VariantName = mainColor.Uk, Status = ModerationStatus.Approved, CreatedAt = created.AddDays(Math.Min(item.AgeDays, i + 2))
                });
            }

            product.ReviewsCount = texts.Count;
            product.AverageRating = Math.Round(texts.Average(t => t.Rating), 2);
            if (!ratingsBySeller.TryGetValue(item.Seller, out var list)) ratingsBySeller[item.Seller] = list = new List<int>();
            list.AddRange(texts.Select(t => t.Rating));

            _db.Products.Add(product);
        }

        foreach (var (name, ratings) in ratingsBySeller) sellers[name].Rating = Math.Round(ratings.Average(), 2);

        // ---------- Банери ----------
        if (!await _db.Banners.AnyAsync(ct))
        {
            async Task Banner(BannerPlacement placement, int order, string shape, string tone, string target,
                string uk, string en, string? subUk, string? subEn, string buttonUk, string buttonEn) =>
                _db.Banners.Add(new Banner
                {
                    Placement = placement, SortOrder = order, TargetUrl = target, TitleUk = uk, TitleEn = en,
                    SubtitleUk = subUk, SubtitleEn = subEn, ButtonTextUk = buttonUk, ButtonTextEn = buttonEn,
                    ImageUrl = await UploadAsync(placement is BannerPlacement.Promo ? DemoArt.Product(shape, tone) : DemoArt.Banner(shape, tone), "banners", ct)
                });

            await Banner(BannerPlacement.Hero, 0, "headphones", "silver", "/catalog/technology", "Відкрий свій світ", "Discover your world",
                "Техніка, дім, мода, краса та більше - в одному місці.", "Technology, home, fashion, beauty and more - in one place.", "До покупок", "Shop now");
            await Banner(BannerPlacement.Hero, 1, "sneaker", "white", "/catalog/fashion", "Новий ритм міста", "New city rhythm",
                "Взуття, сумки та окуляри сезону.", "Shoes, bags and eyewear of the season.", "Дивитися", "Explore");
            await Banner(BannerPlacement.Hero, 2, "lamp", "orange", "/catalog/home-living", "Світло для дому", "Light for your home",
                "Лампи й декор, що змінюють простір.", "Lamps and decor that change your space.", "Обрати", "Choose");
            await Banner(BannerPlacement.Promo, 0, "vase", "silver", "/sale", "Весняний розпродаж", "Spring sale",
                "До -20% на вибрані товари", "Up to -20% on selected items", "До знижок", "See deals");
            await Banner(BannerPlacement.Collection, 0, "chair", "silver", "/catalog/furniture", "Нова колекція", "New collection",
                "Речі для дому", "Home objects", "Дивитися", "Explore");
            await Banner(BannerPlacement.Wide, 0, "lamp", "silver", "/catalog/home-living", "Стиль для вашого простору", "Style for your space",
                "Дім і затишок", "Home & Living", "Відкрити", "Discover");
            await Banner(BannerPlacement.Search, 0, "headphones", "black", "/search?q=A-7", "Чуй кожну деталь", "Hear every detail",
                "VOXO / Серія A-7", "VOXO / A-7 Series", "До серії", "Explore series");
        }

        if (!await _db.PromoCodes.IgnoreQueryFilters().AnyAsync(p => p.Code == "KYI10", ct))
        {
            _db.PromoCodes.Add(new PromoCode { Code = "KYI10", DiscountPercent = 10, MinOrderAmount = 1000, ValidFrom = now.AddDays(-1), ValidTo = now.AddYears(1) });
        }

        await _db.SaveChangesAsync(ct);
    }

    private async Task<string> UploadAsync(string svg, string folder, CancellationToken ct)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
        return await _storage.UploadAsync(stream, "demo.svg", "image/svg+xml", folder, ct);
    }
}
