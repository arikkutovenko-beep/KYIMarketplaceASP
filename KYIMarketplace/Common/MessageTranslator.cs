using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Filters;

namespace KYIMarketplace.Common;

/// <summary>
/// Мова повідомлень API (ТЗ п. 5: українська та англійська). Визначається за ?lang=uk|en,
/// а якщо параметра немає - за заголовком Accept-Language. За замовчуванням - українська.
/// </summary>
public static class RequestLanguage
{
    public static bool IsEnglish(HttpContext context)
    {
        var lang = context.Request.Query["lang"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(lang)) return lang.StartsWith("en", StringComparison.OrdinalIgnoreCase);

        var preferred = context.Request.GetTypedHeaders().AcceptLanguage
            .OrderByDescending(l => l.Quality ?? 1)
            .Select(l => l.Value.Value ?? string.Empty)
            .FirstOrDefault(l => l.StartsWith("uk", StringComparison.OrdinalIgnoreCase) || l.StartsWith("en", StringComparison.OrdinalIgnoreCase));

        return preferred?.StartsWith("en", StringComparison.OrdinalIgnoreCase) == true;
    }
}

/// <summary>
/// Переклад повідомлень на виході з API. У коді повідомлення пишуться українською; новий текст додавайте й сюди.
/// Якщо перекладу немає - повертається оригінал, а машинний код помилки (extensions.code) від мови не залежить.
/// </summary>
public static class MessageTranslator
{
    public static string ForRequest(HttpContext context, string message) =>
        RequestLanguage.IsEnglish(context) ? ToEnglish(message) : message;

    private const string ShopReviewNote = " Магазин почне працювати після перевірки адміністратором.";

    public static string ToEnglish(string message)
    {
        if (English.TryGetValue(message, out var exact)) return exact;
        // реєстрація продавця: звичайне повідомлення + примітка про перевірку магазину
        if (message.EndsWith(ShopReviewNote)) return ToEnglish(message[..^ShopReviewNote.Length]) + " Your shop will open after an administrator reviews it.";
        foreach (var (pattern, replacement) in EnglishPatterns)
        {
            if (pattern.IsMatch(message)) return pattern.Replace(message, replacement);
        }

        return message;
    }

    /// <summary>Стандартні повідомлення валідації ASP.NET - українською.</summary>
    public static string ValidationToUkrainian(string message)
    {
        foreach (var (pattern, replacement) in ValidationPatterns)
        {
            if (pattern.IsMatch(message)) return pattern.Replace(message, replacement);
        }

        // власні повідомлення атрибутів уже написані українською
        return message.Any(c => c is >= 'А' and <= 'я' or 'і' or 'ї' or 'є') ? message : "Некоректне значення.";
    }

    private static Regex R(string pattern) => new(pattern, RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.Singleline);

    private static readonly (Regex Pattern, string Replacement)[] ValidationPatterns =
    {
        (R(@"^The .+ field is required\.$"), "Це поле обов'язкове."),
        (R(@"^A non-empty request body is required\.$"), "Тіло запиту порожнє."),
        (R(@"^The .+ field is not a valid e-mail address\.$"), "Некоректна електронна пошта."),
        (R(@"^The .+ field is not a valid phone number\.$"), "Некоректний номер телефону."),
        (R(@"^The field .+ must be a string with a minimum length of (\d+) and a maximum length of (\d+)\.$"), "Довжина має бути від $1 до $2 символів."),
        (R(@"^The field .+ must be a string with a maximum length of (\d+)\.$"), "Максимальна довжина - $1 символів."),
        (R(@"^The field .+ must be a string or array type with a minimum length of '(\d+)'\.$"), "Мінімальна кількість - $1."),
        (R(@"^The field .+ must be a string or array type with a maximum length of '(\d+)'\.$"), "Максимальна кількість - $1."),
        (R(@"^The field .+ must be between (.+) and (.+)\.$"), "Значення має бути від $1 до $2.")
    };

    private static readonly (Regex Pattern, string Replacement)[] EnglishPatterns =
    {
        (R(@"^Перехід зі статусу (\w+) у (\w+) неможливий\.$"), "Cannot change the status from $1 to $2."),
        (R(@"^Недостатньо товару в наявності: (.+)\.$"), "Not enough items in stock: $1."),
        (R(@"^Максимум (\d+) фото\.$"), "Up to $1 photos are allowed."),
        (R(@"^Максимум (\d+) зображень на варіант\.$"), "Up to $1 images per variant are allowed."),
        (R(@"^Артикул вже використовується: (.+)\.$"), "This SKU is already in use: $1."),
        (R(@"^Мінімальна сума замовлення для цього промокоду - (.+) грн\.$"), "The minimum order amount for this promo code is $1 UAH."),
        (R(@"^Реєстрація доступна з (\d+) років\.$"), "You must be at least $1 years old to register."),
        (R(@"^Знижки скасовано для (\d+) варіантів\.$"), "Discounts removed from $1 variants."),
        (R(@"^Знижку застосовано до (\d+) варіантів\.$"), "Discount applied to $1 variants."),
        (R(@"^Роль змінено на (\w+)\.$"), "The role has been changed to $1."),
        // у режимі розробки до тексту додається опис винятку в дужках
        (R(@"^Конфлікт даних \(можливо, запис уже існує або пов'язаний з іншими даними\)\.(.*)$"), "Data conflict (the record may already exist or be linked to other data).$1"),
        (R(@"^Внутрішня помилка сервера\. Спробуйте ще раз за хвилину\.(.*)$"), "Internal server error. Please try again in a minute.$1"),
        (R(@"^Потрібна авторизація\.(.*)$"), "Authorization is required.$1")
    };

    private static readonly Dictionary<string, string> English = new()
    {
        // не знайдено
        ["Товар не знайдено."] = "Product not found.",
        ["Замовлення не знайдено."] = "Order not found.",
        ["Відгук не знайдено."] = "Review not found.",
        ["Питання не знайдено."] = "Question not found.",
        ["Відповідь не знайдено."] = "Answer not found.",
        ["Користувача не знайдено."] = "User not found.",
        ["Категорію не знайдено."] = "Category not found.",
        ["Батьківську категорію не знайдено."] = "Parent category not found.",
        ["Профіль продавця не знайдено."] = "Seller profile not found.",
        ["Продавця не знайдено."] = "Seller not found.",
        ["Магазин не знайдено."] = "Shop not found.",
        ["Бренд не знайдено."] = "Brand not found.",
        ["Сторінку не знайдено."] = "Page not found.",
        ["Промокод не знайдено."] = "Promo code not found.",
        ["Варіант не знайдено."] = "Variant not found.",
        ["Банер не знайдено."] = "Banner not found.",
        ["Адресу не знайдено."] = "Address not found.",
        ["Характеристику не знайдено."] = "Attribute not found.",
        ["Зображення не знайдено."] = "Image not found.",
        ["Звернення не знайдено."] = "Message not found.",
        ["Скаргу не знайдено."] = "Complaint not found.",
        ["Валюту не знайдено."] = "Currency not found.",

        // реєстрація, вхід, профіль
        ["Акаунт заблоковано."] = "This account is blocked.",
        ["Невірний логін або пароль."] = "Incorrect login or password.",
        ["Забагато невдалих спроб входу. Спробуйте через 15 хвилин."] = "Too many failed sign-in attempts. Please try again in 15 minutes.",
        ["Забагато запитів. Спробуйте за хвилину."] = "Too many requests. Please try again in a minute.",
        ["Некоректний номер телефону."] = "Invalid phone number.",
        [PasswordPolicy.Message] = "The password must be at least 8 characters long and contain a letter, a digit and a symbol.",
        ["Користувач з такою електронною поштою вже існує."] = "A user with this email already exists.",
        ["Користувач з таким номером телефону вже існує."] = "A user with this phone number already exists.",
        ["Цей номер телефону вже використовується."] = "This phone number is already in use.",
        ["Потрібно прийняти Умови використання та Політику конфіденційності."] = "You must accept the Terms of Use and the Privacy Policy.",
        ["Підтвердіть електронну пошту, щоб увійти."] = "Please confirm your email to sign in.",
        ["Поточний пароль невірний."] = "The current password is incorrect.",
        ["Google-токен недійсний."] = "Invalid Google token.",
        ["Refresh-токен недійсний."] = "Invalid refresh token.",
        ["Термін дії сесії минув."] = "Your session has expired.",
        ["Посилання недійсне."] = "The link is invalid.",
        ["Посилання недійсне або термін його дії минув."] = "The link is invalid or has expired.",
        ["Дата народження не може бути в майбутньому."] = "The date of birth cannot be in the future.",
        ["Некоректна дата народження."] = "Invalid date of birth.",
        ["Реєстрація успішна."] = "Registration successful.",
        ["Реєстрація успішна. Перевірте пошту, щоб підтвердити електронну адресу."] = "Registration successful. Check your inbox to confirm your email.",
        ["Електронну пошту підтверджено."] = "Your email has been confirmed.",
        ["Якщо акаунт існує, лист надіслано."] = "If the account exists, an email has been sent.",
        ["Якщо акаунт існує, інструкцію надіслано на пошту."] = "If the account exists, instructions have been sent by email.",
        ["Пароль змінено."] = "Your password has been changed.",
        ["Пароль змінено. Увійдіть з новим паролем."] = "Your password has been changed. Sign in with the new password.",

        // кошик, промокоди, оформлення
        ["Кошик порожній."] = "Your cart is empty.",
        ["Товару немає в наявності."] = "This item is out of stock.",
        ["Товару немає в кошику."] = "This item is not in the cart.",
        ["Товару немає серед відкладених."] = "This item is not in the saved list.",
        ["Промокод не знайдено або він неактивний."] = "The promo code was not found or is inactive.",
        ["Термін дії промокоду минув або ще не розпочався."] = "The promo code has expired or is not active yet.",
        ["Ліміт використань промокоду вичерпано."] = "The promo code has reached its usage limit.",
        ["Невідомий спосіб доставки."] = "Unknown delivery method.",
        ["Невідомий спосіб оплати."] = "Unknown payment method.",
        ["Вкажіть місто та адресу/відділення доставки."] = "Enter the city and the delivery address or branch.",
        ["Цей спосіб доставки тимчасово недоступний."] = "This delivery method is temporarily unavailable.",
        ["Деякі товари з кошика більше недоступні. Оновіть кошик."] = "Some items in your cart are no longer available. Please refresh the cart.",
        ["Хтось встиг купити частину товарів. Оновіть кошик."] = "Someone has just bought some of these items. Please refresh the cart.",
        ["Для цього замовлення оплата недоступна."] = "Payment is not available for this order.",
        ["Це замовлення вже не можна скасувати."] = "This order can no longer be cancelled.",
        ["Замовлення оплачено - для скасування зверніться до підтримки."] = "The order is paid - contact support to cancel it.",
        ["Частину замовлення вже відправлено - скасування неможливе."] = "Part of the order has already been shipped and cannot be cancelled.",
        ["Сума не може бути від'ємною."] = "The amount cannot be negative.",
        ["Сервіс Нової пошти тимчасово недоступний."] = "The Nova Poshta service is temporarily unavailable.",
        ["Вкажіть cityRef."] = "Enter cityRef.",
        ["Для порівняння виберіть від 2 до 4 товарів."] = "Choose 2 to 4 products to compare.",

        // відгуки, питання, скарги
        ["Ви не можете залишати відгуки."] = "You cannot leave reviews.",
        ["Ви не можете редагувати відгуки."] = "You cannot edit reviews.",
        ["Ви не можете ставити питання."] = "You cannot ask questions.",
        ["Ви не можете відповідати."] = "You cannot post answers.",
        ["Залишити відгук можуть лише покупці, які отримали цей товар."] = "Only customers who have received this product can review it.",
        ["Ви вже залишали відгук на цей товар."] = "You have already reviewed this product.",
        ["Не можна голосувати за власний відгук."] = "You cannot vote for your own review.",
        ["Голос уже враховано. Оновіть сторінку."] = "Your vote has already been counted. Please refresh the page.",
        ["Не можна скаржитись на власний відгук."] = "You cannot report your own review.",
        ["Не можна скаржитись на власне питання."] = "You cannot report your own question.",
        ["Ви вже надіслали скаргу."] = "You have already sent a complaint.",
        ["Ви вже надіслали скаргу на цей відгук."] = "You have already reported this review.",
        ["Скаргу надіслано на модерацію."] = "Your complaint has been sent for moderation.",
        ["Питання опубліковано."] = "Your question has been published.",
        ["Питання надіслано на модерацію."] = "Your question has been sent for moderation.",
        ["Відповідь опубліковано."] = "Your answer has been published.",
        ["Відповідь надіслано на модерацію."] = "Your answer has been sent for moderation.",

        // контакти та розсилка
        ["Невідома тема звернення."] = "Unknown message topic.",
        ["Забагато звернень. Спробуйте пізніше."] = "Too many messages. Please try again later.",
        ["Дякуємо! Ми відповімо на вашу пошту протягом 24 годин."] = "Thank you! We will reply to your email within 24 hours.",
        ["Дякуємо! Ви підписані на новини."] = "Thank you! You are subscribed to our news.",
        ["Ви відписалися від розсилки."] = "You have unsubscribed from the newsletter.",

        // файли
        ["Файл порожній."] = "The file is empty.",
        ["Максимальний розмір зображення - 5 МБ."] = "The maximum image size is 5 MB.",
        ["Дозволені формати: JPEG, PNG, WEBP."] = "Allowed formats: JPEG, PNG, WEBP.",
        ["Додайте хоча б один файл."] = "Add at least one file.",

        // товари та магазин
        ["Вкажіть продавця (sellerId)."] = "Specify the seller (sellerId).",
        ["Артикули варіантів мають бути унікальними."] = "Variant SKUs must be unique.",
        ["Стара ціна має бути більшою за поточну."] = "The old price must be higher than the current price.",
        ["Характеристики містять дублікати."] = "The attributes contain duplicates.",
        ["Деякі характеристики не належать до цієї категорії."] = "Some attributes do not belong to this category.",
        ["Не можна видалити єдиний варіант товару."] = "The only variant of a product cannot be deleted.",
        ["Магазин очікує схвалення адміністратором."] = "The shop is waiting for administrator approval.",
        ["Заявку магазину відхилено. Виправте профіль магазину й подайте повторно."] = "The shop application was rejected. Correct the shop profile and submit it again.",
        ["Магазин заблоковано адміністратором."] = "The shop has been blocked by an administrator.",
        ["Продавець може встановити лише статус Processing або Shipped."] = "A seller can only set the Processing or Shipped status.",
        ["Стан цього замовлення вже не можна змінити."] = "The state of this order can no longer be changed.",
        ["Ваші позиції в цьому замовленні скасовано."] = "Your items in this order have been cancelled.",
        ["Частина позицій уже в цьому або пізнішому стані."] = "Some items are already in this or a later state.",
        ["Замовлення ще не оплачено - відправка неможлива."] = "The order has not been paid yet and cannot be shipped.",
        ["Вкажіть номер ТТН відправлення."] = "Enter the shipment tracking number.",
        ["Початкова дата має бути не пізнішою за кінцеву."] = "The start date must not be later than the end date.",

        // адміністрування
        ["Бренд з такою назвою вже існує."] = "A brand with this name already exists.",
        ["Неможливо видалити бренд, до якого прив'язані товари."] = "A brand with products cannot be deleted.",
        ["Неможливо перемістити категорію всередину самої себе."] = "A category cannot be moved inside itself.",
        ["Спочатку видаліть або перемістіть підкатегорії."] = "Delete or move the subcategories first.",
        ["У категорії є товари - перемістіть їх перед видаленням."] = "The category contains products - move them before deleting it.",
        ["Додайте зображення банера."] = "Add a banner image.",
        ["Невідоме місце банера."] = "Unknown banner placement.",
        ["Промокод з таким кодом вже існує."] = "A promo code with this code already exists.",
        ["Дата завершення має бути пізнішою за дату початку."] = "The end date must be later than the start date.",
        ["Максимальна знижка має бути більшою за 0."] = "The maximum discount must be greater than 0.",
        ["Ліміт використань має бути більшим за 0."] = "The usage limit must be greater than 0.",
        ["Вкажіть хоча б один критерій: categoryId, productIds, sellerId або brandId."] = "Specify at least one criterion: categoryId, productIds, sellerId or brandId.",
        ["Slug: лише a-z, 0-9 і дефіс."] = "Slug: only a-z, 0-9 and hyphens.",
        ["Сторінка з таким slug вже існує."] = "A page with this slug already exists.",
        ["Невідома категорія."] = "Unknown category.",
        ["Невідомий статус."] = "Unknown status.",
        ["Недопустима роль."] = "Invalid role.",
        ["Не можна змінювати власну роль."] = "You cannot change your own role.",
        ["Не можна блокувати власний акаунт."] = "You cannot block your own account.",
        ["Спочатку змініть роль адміністратора."] = "Change the administrator's role first.",
        ["Офіційний магазин платформи не можна відхилити чи заблокувати."] = "The official platform shop cannot be rejected or blocked.",
        ["Магазин не заблоковано."] = "The shop is not blocked.",
        ["Вкажіть причину."] = "Enter a reason.",
        ["Курс базової валюти завжди дорівнює 1."] = "The base currency rate is always 1.",
        ["Базову валюту не можна вимкнути."] = "The base currency cannot be disabled.",
        ["Має залишитися хоча б один доступний спосіб доставки."] = "At least one delivery method must remain available.",
        ["Скаргу вже оброблено."] = "The complaint has already been processed.",
        ["Скаргу відхилено."] = "The complaint has been rejected.",
        ["Скаргу задоволено, контент видалено."] = "The complaint has been accepted and the content removed.",
        ["Користувача заблоковано."] = "The user has been blocked.",
        ["Користувача розблоковано."] = "The user has been unblocked.",
        ["Відповідь надіслано."] = "The reply has been sent.",
        ["Статус змінено."] = "The status has been changed."
    };
}

/// <summary>Перекладає ProblemDetails і MessageResponse мовою запиту безпосередньо перед відправленням.</summary>
public sealed class MessageTranslationFilter : IResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is not ObjectResult result) return;
        var english = RequestLanguage.IsEnglish(context.HttpContext);

        switch (result.Value)
        {
            case ValidationProblemDetails validation:
                validation.Title = english ? "Validation error" : "Помилка заповнення";
                validation.Detail ??= english ? "Please check the highlighted fields." : "Перевірте правильність заповнення полів.";
                validation.Extensions.TryAdd("code", "VALIDATION_ERROR");
                Func<string, string> translate = english ? MessageTranslator.ToEnglish : MessageTranslator.ValidationToUkrainian;
                foreach (var key in validation.Errors.Keys.ToList())
                {
                    validation.Errors[key] = validation.Errors[key].Select(translate).Distinct().ToArray();
                }

                break;

            case ProblemDetails { Detail: not null } problem when english:
                problem.Detail = MessageTranslator.ToEnglish(problem.Detail);
                break;

            case MessageResponse message when english:
                result.Value = new MessageResponse(MessageTranslator.ToEnglish(message.Message));
                break;
        }
    }

    public void OnResultExecuted(ResultExecutedContext context) { }
}
