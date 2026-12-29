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

    // Variants: колір варіанта і його фото (файл із папки DemoImages, вирізаний з макета Figma)
    private sealed record Item(string Category, string Brand, string NameUk, string NameEn, string ShortUk, string ShortEn,
        decimal Price, decimal? OldPrice, int Stock, int Sales, int AgeDays, int Stars, string Seller, (string Color, string Image)[] Variants, (string Attr, string Uk, string En)[] Attrs);

    private const string Kyi = "KYI Marketplace";
    private const string Home = "Nova Home Store";
    private const string Style = "Urban Style";

    // slug, батько, назви, фото
    private static readonly (string Slug, string? Parent, string Uk, string En, string Image)[] CategorySeeds =
    {
        ("technology", null, "Техніка", "Technology", "cat-technology"),
        ("fashion", null, "Мода", "Fashion", "cat-fashion"),
        ("home-living", null, "Дім і затишок", "Home & Living", "cat-home"),
        ("beauty", null, "Краса", "Beauty", "cat-beauty"),
        ("sport", null, "Спорт", "Sport", "cat-sport"),
        ("hobby-creative", null, "Хобі та творчість", "Hobby & Creative", "cat-hobby"),
        ("headphones", "technology", "Навушники", "Headphones", "headphones-a7"),
        ("earbuds", "technology", "Бездротові вкладиші", "Earbuds", "pods"),
        ("speakers", "technology", "Колонки", "Speakers", "speaker"),
        ("microphones", "technology", "Мікрофони", "Microphones", "microphone"),
        ("wearables", "technology", "Розумні годинники", "Wearables", "pulse"),
        ("cameras", "technology", "Фотокамери", "Cameras", "camera-blue"),
        ("accessories", "technology", "Аксесуари", "Accessories", "kit"),
        ("bags", "fashion", "Сумки", "Bags", "bag-burgundy"),
        ("eyewear", "fashion", "Окуляри", "Eyewear", "ray-silver"),
        ("watches", "fashion", "Наручні годинники", "Watches", "watch-minimal"),
        ("lighting", "home-living", "Освітлення", "Lighting", "lamp-orange"),
        ("decor", "home-living", "Декор", "Decor", "vase-terracotta"),
        ("furniture", "home-living", "Меблі", "Furniture", "chair"),
        ("kitchen", "home-living", "Кухня", "Kitchen", "mug"),
        ("skincare", "beauty", "Догляд за шкірою", "Skincare", "dispenser"),
        ("fitness", "sport", "Фітнес", "Fitness", "mat"),
        ("music", "hobby-creative", "Музика", "Music", "turntable"),
        ("art", "hobby-creative", "Папір і творчість", "Art & Paper", "notebook")
    };

    private static readonly (string Name, bool Featured)[] BrandSeeds =
    {
        ("Sony", true), ("Apple", true), ("Samsung", true), ("Dyson", true), ("MUJI", true), ("Canon", true), ("IKEA", true), ("Nike", true),
        ("VOXO", false), ("NOVA", false), ("HALO", false), ("KŌAN", false), ("FERRO", false), ("Bloom", false), ("K-Series", false), ("RAY", false)
    };

    private static readonly Dictionary<string, (string Uk, string En)> Colors = new()
    {
        ["silver"] = ("Срібний", "Silver"),
        ["beige"] = ("Бежевий", "Beige"),
        ["brown"] = ("Коричневий", "Brown"),
        ["pink"] = ("Рожевий", "Pink"),
        ["green"] = ("Зелений", "Green"),
        ["darkgreen"] = ("Темно-зелений", "Dark green"),
        ["orange"] = ("Помаранчевий", "Orange"),
        ["red"] = ("Червоний", "Red"),
        ["burgundy"] = ("Бордовий", "Burgundy"),
        ["terracotta"] = ("Теракотовий", "Terracotta"),
        ["amber"] = ("Бурштиновий", "Amber"),
        ["purple"] = ("Фіолетовий", "Purple"),
        ["blue"] = ("Блакитний", "Light blue"),
        ["grey"] = ("Сірий", "Grey")
    };

    private static (string, string, string)[] Audio(string hours) => new[] { ("wireless", "Бездротове", "Wireless"), ("battery", hours, hours) };
    private static (string, string, string)[] Made(string uk, string en) => new[] { ("material", uk, en) };
    private static (string, string, string)[] Volume(string ml) => new[] { ("volume", ml, ml) };

    private static readonly Item[] Items =
    {
        new("headphones", "VOXO", "Навушники A-7", "Headphones A-7", "ANC / 40 год роботи", "ANC / 40H battery", 8260, null, 24, 420, 90, 5, Kyi, new[] { ("silver", "headphones-a7") }, Audio("40")),
        new("headphones", "VOXO", "Бездротові навушники A-7 Lite", "Wireless Headphones A-7 Lite", "Bluetooth 5.3 / 30 год", "Bluetooth 5.3 / 30H", 6600, null, 31, 171, 38, 5, Kyi, new[] { ("green", "headphones-green") }, Audio("30")),
        new("headphones", "VOXO", "Навушники A-7 Studio", "A-7 Studio", "Дротові / Hi-Res", "Wired / Hi-Res", 11990, null, 13, 61, 18, 5, Kyi, new[] { ("silver", "studio") }, new[] { ("wireless", "Дротове", "Wired") }),
        new("earbuds", "NOVA", "Вкладиші Pods Chrome", "Pods Chrome", "Бездротові / IPX5", "True wireless / IPX5", 5270, 7530, 40, 98, 45, 5, Kyi, new[] { ("silver", "pods") }, Audio("24")),
        new("speakers", "HALO", "Колонка Column S", "Column S", "Звук 360° / 24 год", "360° speaker / 24H", 10330, null, 15, 88, 12, 5, Kyi, new[] { ("silver", "speaker") }, Audio("24")),
        new("microphones", "FERRO", "Мікрофон MK-1", "MK-1 Mic", "Конденсаторний / USB-C", "Condenser / USB-C", 7430, null, 11, 52, 8, 5, Kyi, new[] { ("silver", "microphone") }, new[] { ("wireless", "Дротове", "Wired") }),
        new("wearables", "KŌAN", "Годинник Pulse", "Pulse", "Аудіосинхронізація / пульс", "Audio-sync wearable", 13650, null, 3, 90, 70, 5, Kyi, new[] { ("silver", "pulse") }, Audio("48")),
        new("cameras", "K-Series", "Цифрова камера K-100", "K-100 Digital Camera", "24 Мп / 4K", "24MP / 4K", 14485, null, 12, 75, 2, 5, Kyi, new[] { ("green", "camera-green"), ("silver", "camera-silver") }, Array.Empty<(string, string, string)>()),
        new("cameras", "K-Series", "Компактна камера K-50", "K-50 Digital Camera", "20 Мп / Full HD", "20MP / Full HD", 10335, null, 17, 139, 42, 4, Kyi, new[] { ("blue", "camera-blue") }, Array.Empty<(string, string, string)>()),
        new("accessories", "VOXO", "Дорожній кейс A-7", "A-7 Travel Kit", "Для навушників / твердий", "Hard case for headphones", 3690, null, 33, 58, 50, 4, Kyi, new[] { ("grey", "kit") }, Array.Empty<(string, string, string)>()),
        new("bags", "Bloom", "Сумка Bloom Bag", "Bloom Bag", "Натуральна шкіра", "Genuine leather", 5355, null, 16, 405, 65, 5, Style, new[] { ("silver", "bag-silver") }, Made("Шкіра", "Leather")),
        new("bags", "Bloom", "Сумка на плече", "Shoulder Bag", "М'яка шкіра / 24 см", "Soft leather / 24 cm", 3695, null, 14, 158, 33, 5, Style, new[] { ("burgundy", "bag-burgundy") }, Made("Шкіра", "Leather")),
        new("eyewear", "RAY", "Окуляри Ray Sunglasses", "Ray Sunglasses", "UV400 / поляризація", "UV400 / polarised", 4940, null, 21, 67, 4, 4, Style, new[] { ("beige", "ray-beige"), ("silver", "ray-silver") }, Made("Ацетат", "Acetate")),
        new("eyewear", "RAY", "Спортивні окуляри", "Sport Sunglasses", "UV400 / легка оправа", "UV400 / light frame", 2035, 2490, 26, 152, 48, 4, Style, new[] { ("beige", "glasses-sport") }, Made("Пластик", "Plastic")),
        new("watches", "MUJI", "Годинник Minimal", "Minimal Watch", "Шкіряний ремінець", "Leather strap", 4940, null, 9, 136, 58, 5, Style, new[] { ("brown", "watch-minimal") }, Made("Сталь і шкіра", "Steel and leather")),
        new("lighting", "NOVA", "Настільна лампа Nova", "Nova Table Lamp", "Хром / E27", "Chrome / E27", 3695, null, 19, 390, 95, 5, Home, new[] { ("silver", "lamp-silver") }, Made("Метал", "Metal")),
        new("lighting", "NOVA", "Лампа Nova Mini", "Table Lamp Mini", "Глянець / E14", "Gloss / E14", 2865, null, 22, 164, 36, 5, Home, new[] { ("orange", "lamp-orange") }, Made("Метал", "Metal")),
        new("decor", "Bloom", "Ваза Wave", "Wave Vase", "Ручна робота / 28 см", "Handmade / 28 cm", 3280, null, 8, 71, 3, 5, Home, new[] { ("terracotta", "vase-terracotta"), ("silver", "vase-silver") }, Made("Кераміка", "Ceramic")),
        new("decor", "Bloom", "Декоративна чаша", "Decorative Bowl", "Хвиляста форма / 30 см", "Wavy shape / 30 cm", 1870, null, 18, 131, 27, 5, Home, new[] { ("darkgreen", "bowl") }, Made("Кераміка", "Ceramic")),
        new("decor", "MUJI", "Ароматична свічка", "Scented Candle", "Кедр і бурштин / 45 год", "Cedar and amber / 45H", 1040, null, 44, 121, 31, 5, Home, new[] { ("red", "candle") }, Made("Соєвий віск", "Soy wax")),
        new("furniture", "IKEA", "Стілець Line", "Line Chair", "Хромована сталь", "Chromed steel", 4790, 5690, 10, 54, 110, 4, Home, new[] { ("silver", "chair") }, Made("Сталь", "Steel")),
        new("furniture", "Bloom", "Табурет Bubble", "Bubble Stool", "Глянець / 45 см", "Gloss / 45 cm", 4150, null, 11, 47, 14, 5, Home, new[] { ("purple", "stool") }, Made("Пластик", "Plastic")),
        new("kitchen", "MUJI", "Скляний кухоль", "Ribbed Mug", "350 мл / рельєфне скло", "350 ml / ribbed glass", 490, null, 80, 84, 40, 5, Home, new[] { ("pink", "mug") }, Made("Скло", "Glass")),
        new("kitchen", "IKEA", "Склянка Ripple", "Glass Tumbler", "300 мл / рельєфне скло", "300 ml / ribbed glass", 790, null, 52, 127, 24, 4, Home, new[] { ("purple", "tumbler") }, Made("Скло", "Glass")),
        new("skincare", "MUJI", "Дозатор з милом", "Soap Dispenser", "Рідке мило / 300 мл", "Liquid soap / 300 ml", 1205, null, 47, 147, 26, 5, Style, new[] { ("amber", "dispenser") }, Volume("300")),
        new("fitness", "Nike", "Килимок для йоги", "Yoga Mat", "6 мм / нековзний", "6 mm / anti-slip", 1620, null, 38, 143, 35, 5, Kyi, new[] { ("purple", "mat") }, Made("TPE", "TPE")),
        new("music", "FERRO", "Програвач вінілу R-2", "R-2 Turntable", "33/45 об/хв / Bluetooth", "33/45 rpm / Bluetooth", 9790, null, 7, 49, 11, 5, Kyi, new[] { ("beige", "turntable") }, Made("Пластик і метал", "Plastic and metal")),
        new("art", "MUJI", "Нотатник A5", "Notebook A5", "192 сторінки / крапка", "192 pages / dotted", 625, null, 63, 124, 29, 5, Kyi, new[] { ("green", "notebook") }, Made("Папір", "Paper"))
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
                ImageUrl = await UploadAsync(c.Image, "categories", ct)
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
            if (!brands.TryGetValue(name, out var brand))
            {
                brand = new Brand { Name = name, Slug = name.ToLowerInvariant().Replace("ō", "o"), IsFeatured = featured };
                brands[name] = brand;
                _db.Brands.Add(brand);
            }

            // логотипи в макеті є лише для брендів, що показані на головній
            if (featured && brand.LogoUrl == null) brand.LogoUrl = await UploadAsync($"logo-{brand.Slug}", "brands", ct, "png");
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
            var mainColor = Colors[item.Variants[0].Color];
            var created = now.AddDays(-item.AgeDays);

            var product = new Product
            {
                NameUk = item.NameUk, NameEn = item.NameEn,
                Slug = $"{item.Brand}-{item.NameEn}".ToLowerInvariant().Replace("ō", "o").Replace("×", "x").Replace(' ', '-').Replace("--", "-"),
                ShortDescriptionUk = item.ShortUk, ShortDescriptionEn = item.ShortEn,
                DescriptionUk = $"{item.NameUk} від {item.Brand}. {item.ShortUk}. Колір: {string.Join(", ", item.Variants.Select(v => Colors[v.Color].Uk.ToLowerInvariant()))}."
                                + (isAudio ? " Розділ: аудіо." : ""),
                DescriptionEn = $"{item.NameEn} by {item.Brand}. {item.ShortEn}. Finish: {string.Join(", ", item.Variants.Select(v => Colors[v.Color].En.ToLowerInvariant()))}."
                                + (isAudio ? " Section: audio." : ""),
                CategoryId = categories[item.Category].Id, BrandId = brands[item.Brand].Id, SellerId = sellers[item.Seller].Id,
                SalesCount = item.Sales, CreatedAt = created
            };

            foreach (var ((colorKey, image), i) in item.Variants.Select((v, i) => (v, i)))
            {
                var color = Colors[colorKey];
                var variant = new ProductVariant
                {
                    Sku = $"KYI-{index + 1:000}-{color.En.ToUpperInvariant().Replace(" ", "")}",
                    VariantNameUk = color.Uk, VariantNameEn = color.En,
                    Price = item.Price, OldPrice = item.OldPrice,
                    StockQuantity = item.Stock, IsDefault = i == 0, CreatedAt = created
                };
                variant.Images.Add(new ProductImage
                {
                    Url = await UploadAsync(image, "products", ct),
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
            async Task Banner(BannerPlacement placement, int order, string image, string target,
                string uk, string en, string? subUk, string? subEn, string buttonUk, string buttonEn) =>
                _db.Banners.Add(new Banner
                {
                    Placement = placement, SortOrder = order, TargetUrl = target, TitleUk = uk, TitleEn = en,
                    SubtitleUk = subUk, SubtitleEn = subEn, ButtonTextUk = buttonUk, ButtonTextEn = buttonEn,
                    ImageUrl = await UploadAsync(image, "banners", ct)
                });

            await Banner(BannerPlacement.Hero, 0, "banner-hero", "/catalog/technology", "Відкрий свій світ", "Discover your world",
                "Техніка, дім, мода, краса та більше - в одному місці.", "Technology, home, fashion, beauty and more - in one place.", "До покупок", "Shop now");
            await Banner(BannerPlacement.Hero, 1, "banner-hero-detail", "/catalog/technology", "Чистий звук", "Pure sound",
                "Навушники серії A-7: шумозаглушення та 40 годин роботи.", "A-7 series headphones: noise cancelling and 40 hours of battery.", "Дивитися", "Explore");
            await Banner(BannerPlacement.Hero, 2, "banner-hero-wave", "/catalog/home-living", "Нова форма", "A new shape",
                "Декор, світло та меблі для дому.", "Decor, lighting and furniture for your home.", "Обрати", "Choose");
            await Banner(BannerPlacement.Promo, 0, "banner-promo", "/sale", "Весняний розпродаж", "Spring sale",
                "-30% на вибрані категорії", "-30% on selected categories", "До знижок", "See deals");
            await Banner(BannerPlacement.Collection, 0, "banner-collection", "/catalog/furniture", "Нова колекція", "New collection",
                "Речі для дому / 2028", "Home objects / 2028", "Дивитися", "Explore");
            await Banner(BannerPlacement.Wide, 0, "banner-wide", "/catalog/home-living", "Стиль для вашого простору", "Style for your space",
                "Дім і затишок", "Home & Living", "Відкрити", "Discover");
            // підзаголовок банера пошуку - три рядки: серія, опис, назва моделі біля кнопки
            await Banner(BannerPlacement.Search, 0, "banner-search", "/search?q=A-7", "Чуй кожну деталь", "Hear every detail",
                "VOXO / Серія A-7\nПолірований вручну алюміній. Графенові динаміки 40 мм. Лаймовий LED-індикатор.\nA-7",
                "VOXO / A-7 Series\nHand-polished aluminium. 40mm graphene drivers. Lime-signal LED.\nA-7", "До серії", "Explore series");
        }

        if (!await _db.PromoCodes.IgnoreQueryFilters().AnyAsync(p => p.Code == "KYI10", ct))
        {
            _db.PromoCodes.Add(new PromoCode { Code = "KYI10", DiscountPercent = 10, MinOrderAmount = 1000, ValidFrom = now.AddDays(-1), ValidTo = now.AddYears(1) });
        }

        await _db.SaveChangesAsync(ct);
    }

    /// <summary>Фото лежать у папці Persistence/DemoImages і вбудовані в збірку; у базу потрапляє лише посилання на файл у сховищі.</summary>
    private async Task<string> UploadAsync(string image, string folder, CancellationToken ct, string extension = "jpg")
    {
        await using var stream = typeof(DemoDataSeeder).Assembly.GetManifestResourceStream($"DemoImages.{image}.{extension}")
                                 ?? throw new InvalidOperationException($"Demo image '{image}' not found.");
        return await _storage.UploadAsync(stream, $"{image}.{extension}", extension == "png" ? "image/png" : "image/jpeg", folder, ct);
    }
}
