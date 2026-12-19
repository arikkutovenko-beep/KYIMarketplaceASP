using System.Globalization;
using KYIMarketplace.Domain.Entities.Catalog;
using KYIMarketplace.Domain.Entities.Content;
using KYIMarketplace.Domain.Entities.Orders;
using KYIMarketplace.Domain.Entities.Users;
using KYIMarketplace.Domain.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace KYIMarketplace.Infrastructure.Persistence;

public class DbInitializer
{
    private readonly ApplicationDbContext _db;
    private readonly IPasswordHasher<ApplicationUser> _hasher;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DbInitializer> _logger;

    public DbInitializer(
        ApplicationDbContext db,
        IPasswordHasher<ApplicationUser> hasher,
        IConfiguration configuration,
        ILogger<DbInitializer> logger)
    {
        _db = db;
        _hasher = hasher;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task InitializeAsync()
    {
        // Якщо міграцій ще немає (dotnet ef migrations add Initial) - створюємо схему напряму
        if (_db.Database.GetMigrations().Any())
        {
            await _db.Database.MigrateAsync();
        }
        else
        {
            await _db.Database.EnsureCreatedAsync();
        }

        await SeedAdminAsync();
        await SeedOfficialSellerAsync();
        await SeedCurrenciesAsync();
        await SeedDeliveryTariffsAsync();
        await SeedInfoPagesAsync();
        await SeedCompanyPagesAsync();
        await SeedFaqAsync();
    }

    /// <summary>Тарифи доставки за замовчуванням (адмін змінює їх в адмінці).</summary>
    private async Task SeedDeliveryTariffsAsync()
    {
        var existing = await _db.DeliveryTariffs.Select(t => t.DeliveryMethod).ToListAsync();
        var defaults = new[]
        {
            new DeliveryTariff { DeliveryMethod = DeliveryMethod.NovaPoshtaBranch, Price = 80m, FreeFrom = 2000m, EstimatedDaysUk = "1-3 дні", EstimatedDaysEn = "1-3 days" },
            new DeliveryTariff { DeliveryMethod = DeliveryMethod.NovaPoshtaPostomat, Price = 70m, FreeFrom = 2000m, EstimatedDaysUk = "1-3 дні", EstimatedDaysEn = "1-3 days" },
            new DeliveryTariff { DeliveryMethod = DeliveryMethod.Courier, Price = 150m, FreeFrom = 5000m, EstimatedDaysUk = "1-2 дні", EstimatedDaysEn = "1-2 days" },
            new DeliveryTariff { DeliveryMethod = DeliveryMethod.SelfPickup, Price = 0m, FreeFrom = null, EstimatedDaysUk = "Сьогодні-завтра", EstimatedDaysEn = "Today-tomorrow" }
        };

        foreach (var t in defaults.Where(d => !existing.Contains(d.DeliveryMethod))) _db.DeliveryTariffs.Add(t);
        await _db.SaveChangesAsync();
    }

    /// <summary>Стартові інформаційні сторінки (ТЗ п. 4). Тексти - чернетка, адмін редагує їх в адмінці.</summary>
    private async Task SeedInfoPagesAsync()
    {
        if (await _db.InfoPages.IgnoreQueryFilters().AnyAsync()) return;

        _db.InfoPages.AddRange(
            new InfoPage
            {
                Slug = "about", SortOrder = 1, TitleUk = "Про компанію", TitleEn = "About us",
                ContentUk = "# KYI Marketplace\n\nТехніка, дім, мода, краса та багато іншого - в одному місці.\n\nМи об'єднуємо перевірених продавців і офіційні магазини брендів, щоб ви могли купувати швидко та безпечно.",
                ContentEn = "# KYI Marketplace\n\nTechnology, home, fashion, beauty and more - in one place.\n\nWe bring together verified sellers and official brand stores so you can shop fast and safely."
            },
            new InfoPage
            {
                Slug = "delivery-payment", SortOrder = 2, TitleUk = "Доставка й оплата", TitleEn = "Delivery & payment",
                ContentUk = "## Доставка\n\n- Відділення або поштомат Нової пошти\n- Кур'єрська доставка\n- Самовивіз\n\nАктуальні ціни та пороги безкоштовної доставки показуються під час оформлення замовлення.\n\n## Оплата\n\n- Онлайн-оплата карткою\n- Післяплата при отриманні",
                ContentEn = "## Delivery\n\n- Nova Poshta branch or parcel locker\n- Courier delivery\n- Self pickup\n\nCurrent prices and free delivery thresholds are shown at checkout.\n\n## Payment\n\n- Online card payment\n- Cash on delivery"
            },
            new InfoPage
            {
                Slug = "returns", SortOrder = 3, TitleUk = "Повернення", TitleEn = "Returns",
                ContentUk = "## Повернення протягом 14 днів\n\n1. Зверніться до підтримки через форму на сторінці контактів, вказавши номер замовлення.\n2. Запакуйте товар в оригінальне пакування з усією комплектацією.\n3. Надішліть посилку Новою поштою.\n4. Кошти повертаються протягом 3-5 робочих днів.\n\nНе підлягають поверненню: відкриті засоби гігієни та косметика, персоналізовані товари.",
                ContentEn = "## 14-day returns\n\n1. Contact support via the form on the contacts page with your order number.\n2. Pack the item in its original packaging with all accessories.\n3. Ship the parcel via Nova Poshta.\n4. Refunds are issued within 3-5 business days.\n\nNon-returnable: opened hygiene and beauty products, personalised items."
            },
            new InfoPage
            {
                Slug = "contacts", SortOrder = 4, TitleUk = "Контакти", TitleEn = "Contacts",
                ContentUk = "## Служба підтримки\n\nПн-Нд, 08:00-22:00\n\n- Телефон: 0 800 000 000 (безкоштовно по Україні)\n- Email: support@kyi.local\n\nАбо напишіть нам через форму нижче.",
                ContentEn = "## Customer support\n\nMon-Sun, 08:00-22:00\n\n- Phone: 0 800 000 000 (toll-free in Ukraine)\n- Email: support@kyi.local\n\nOr write to us using the form below."
            },
            new InfoPage
            {
                Slug = "terms", SortOrder = 5, TitleUk = "Умови використання", TitleEn = "Terms of use",
                ContentUk = "## Умови використання\n\nКористуючись сайтом, ви погоджуєтесь з правилами маркетплейсу. Текст умов додається адміністратором.",
                ContentEn = "## Terms of use\n\nBy using the site you agree to the marketplace rules. The full text is added by the administrator."
            },
            new InfoPage
            {
                Slug = "privacy", SortOrder = 6, TitleUk = "Політика конфіденційності", TitleEn = "Privacy policy",
                ContentUk = "## Політика конфіденційності\n\nМи обробляємо персональні дані лише для виконання замовлень і не передаємо їх третім особам без потреби.",
                ContentEn = "## Privacy policy\n\nWe process personal data only to fulfil orders and do not share it with third parties unless necessary."
            });

        await _db.SaveChangesAsync();
    }

    /// <summary>Сторінки з футера (Company): додаються і в наявну базу, але видалені адміністратором не повертаються.</summary>
    private async Task SeedCompanyPagesAsync()
    {
        var pages = new[]
        {
            new InfoPage
            {
                Slug = "careers", SortOrder = 7, TitleUk = "Кар'єра", TitleEn = "Careers",
                ContentUk = "## Робота в KYI\n\nНаразі відкритих вакансій немає. Надсилайте резюме через форму на сторінці контактів - ми зв'яжемося, коли з'явиться відповідна позиція.",
                ContentEn = "## Work at KYI\n\nThere are no open positions right now. Send us your CV via the form on the contacts page and we will get in touch when a suitable role opens."
            },
            new InfoPage
            {
                Slug = "press", SortOrder = 8, TitleUk = "Для преси", TitleEn = "Press",
                ContentUk = "## Для медіа\n\nІз запитів щодо коментарів і матеріалів пишіть через форму на сторінці контактів.",
                ContentEn = "## For media\n\nFor comments and press materials, please write to us using the form on the contacts page."
            }
        };

        var existing = await _db.InfoPages.IgnoreQueryFilters().Select(p => p.Slug).ToListAsync();
        _db.InfoPages.AddRange(pages.Where(p => !existing.Contains(p.Slug)));
        await _db.SaveChangesAsync();
    }

    private async Task SeedFaqAsync()
    {
        if (await _db.FaqItems.IgnoreQueryFilters().AnyAsync()) return;

        _db.FaqItems.AddRange(
            new FaqItem { Category = FaqCategory.Orders, SortOrder = 1,
                QuestionUk = "Як відстежити замовлення?", QuestionEn = "How do I track my order?",
                AnswerUk = "Відкрийте Кабінет -> Замовлення. Гості можуть відстежити замовлення за номером та email на сторінці \"Відстежити замовлення\". Про кожну зміну статусу ми надсилаємо лист.",
                AnswerEn = "Go to Account -> Orders. Guests can track an order by its number and email on the \"Track order\" page. We email you at every status change." },
            new FaqItem { Category = FaqCategory.Orders, SortOrder = 2,
                QuestionUk = "Чи можна скасувати замовлення?", QuestionEn = "Can I cancel my order?",
                AnswerUk = "Так, доки замовлення не відправлено й не оплачено онлайн - у кабінеті натисніть \"Скасувати\".",
                AnswerEn = "Yes, until the order is shipped or paid online - press \"Cancel\" in your account." },
            new FaqItem { Category = FaqCategory.Delivery, SortOrder = 1,
                QuestionUk = "Скільки коштує доставка?", QuestionEn = "How much does delivery cost?",
                AnswerUk = "Вартість залежить від способу доставки. Від певної суми замовлення доставка безкоштовна - деталі на сторінці \"Доставка й оплата\".",
                AnswerEn = "It depends on the delivery method. Above a certain order amount delivery is free - see the \"Delivery & payment\" page." },
            new FaqItem { Category = FaqCategory.Payment, SortOrder = 1,
                QuestionUk = "Які способи оплати доступні?", QuestionEn = "Which payment methods are available?",
                AnswerUk = "Онлайн-оплата карткою та післяплата при отриманні.",
                AnswerEn = "Online card payment and cash on delivery." },
            new FaqItem { Category = FaqCategory.Returns, SortOrder = 1,
                QuestionUk = "Як повернути товар?", QuestionEn = "How do I return an item?",
                AnswerUk = "Протягом 14 днів зверніться до підтримки через форму \"Напишіть нам\" і вкажіть номер замовлення.",
                AnswerEn = "Within 14 days contact support via the \"Write to us\" form and include your order number." },
            new FaqItem { Category = FaqCategory.Account, SortOrder = 1,
                QuestionUk = "Як змінити пароль?", QuestionEn = "How do I change my password?",
                AnswerUk = "Кабінет -> Профіль -> Змінити пароль. Якщо ви забули пароль - скористайтеся \"Забули пароль?\" на сторінці входу.",
                AnswerEn = "Account -> Profile -> Change password. If you forgot it, use \"Forgot?\" on the sign-in page." });

        await _db.SaveChangesAsync();
    }

    private async Task SeedAdminAsync()
    {
        var email = (_configuration["Seed:AdminEmail"] ?? "admin@kyimarketplace.local").Trim().ToLowerInvariant();
        var password = _configuration["Seed:AdminPassword"];

        if (string.IsNullOrWhiteSpace(password))
        {
            _logger.LogWarning("Seed:AdminPassword is not configured - admin user was not created.");
            return;
        }

        if (await _db.Users.AnyAsync(u => u.Email == email))
        {
            return;
        }

        var admin = new ApplicationUser
        {
            Email = email,
            EmailConfirmed = true,
            FirstName = "Admin",
            LastName = "KYI",
            Role = UserRole.Admin
        };
        admin.PasswordHash = _hasher.HashPassword(admin, password);

        _db.Users.Add(admin);
        await _db.SaveChangesAsync();
    }

    private async Task SeedOfficialSellerAsync()
    {
        if (await _db.Sellers.AnyAsync(s => s.IsOfficialPlatform))
        {
            return;
        }

        _db.Sellers.Add(new Seller
        {
            Name = "KYI Marketplace",
            Description = "Офіційний продавець платформи",
            IsOfficialPlatform = true,
            Rating = 5,
            Status = SellerStatus.Approved,
            StatusChangedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
    }

    /// <summary>Валюти для перемикача UAH / USD. Курс USD - фіксований (Currency:UsdRate), адмін може змінити в адмінці.</summary>
    private async Task SeedCurrenciesAsync()
    {
        if (!await _db.CurrencyRates.AnyAsync(c => c.Code == "UAH"))
        {
            _db.CurrencyRates.Add(new CurrencyRate
            {
                Code = "UAH", Symbol = "₴", NameUk = "Гривня", NameEn = "Hryvnia",
                RateToBase = 1m, IsBase = true, SortOrder = 0
            });
        }

        if (!await _db.CurrencyRates.AnyAsync(c => c.Code == "USD"))
        {
            var rate = decimal.TryParse(_configuration["Currency:UsdRate"], NumberStyles.Number, CultureInfo.InvariantCulture, out var r) && r > 0
                ? r
                : 41.5m;

            _db.CurrencyRates.Add(new CurrencyRate
            {
                Code = "USD", Symbol = "$", NameUk = "Долар США", NameEn = "US Dollar",
                RateToBase = rate, SortOrder = 1
            });
        }

        await _db.SaveChangesAsync();
    }
}
