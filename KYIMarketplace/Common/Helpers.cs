using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace KYIMarketplace.Common;

public static class PhoneHelper
{
    /// <summary>Приводить номер до формату +380XXXXXXXXX. Повертає null, якщо номер некоректний.</summary>
    public static string? Normalize(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return null;
        }

        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.Length == 10 && digits.StartsWith('0'))
        {
            digits = "38" + digits;
        }

        return digits.Length is >= 11 and <= 15 ? "+" + digits : null;
    }
}

public static class SlugHelper
{
    private static readonly Dictionary<char, string> Map = new()
    {
        ['а'] = "a", ['б'] = "b", ['в'] = "v", ['г'] = "h", ['ґ'] = "g", ['д'] = "d", ['е'] = "e",
        ['є'] = "ye", ['ж'] = "zh", ['з'] = "z", ['и'] = "y", ['і'] = "i", ['ї'] = "yi", ['й'] = "y",
        ['к'] = "k", ['л'] = "l", ['м'] = "m", ['н'] = "n", ['о'] = "o", ['п'] = "p", ['р'] = "r",
        ['с'] = "s", ['т'] = "t", ['у'] = "u", ['ф'] = "f", ['х'] = "kh", ['ц'] = "ts", ['ч'] = "ch",
        ['ш'] = "sh", ['щ'] = "shch", ['ь'] = "", ['ю'] = "yu", ['я'] = "ya", ['ы'] = "y", ['э'] = "e",
        ['ъ'] = "", ['ё'] = "yo"
    };

    public static string Generate(string text)
    {
        var sb = new StringBuilder();
        foreach (var ch in text.Trim().ToLowerInvariant())
        {
            if (Map.TryGetValue(ch, out var replacement))
            {
                sb.Append(replacement);
            }
            else if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'))
            {
                sb.Append(ch);
            }
            else if (ch == '\'' || ch == '’' || ch == 'ʼ')
            {
                continue;
            }
            else if (sb.Length > 0 && sb[^1] != '-')
            {
                sb.Append('-');
            }
        }

        return sb.ToString().Trim('-');
    }

    public static async Task<string> EnsureUniqueAsync(string baseSlug, Func<string, Task<bool>> exists)
    {
        if (string.IsNullOrWhiteSpace(baseSlug))
        {
            baseSlug = "item";
        }

        var slug = baseSlug;
        var i = 1;
        while (await exists(slug))
        {
            slug = $"{baseSlug}-{++i}";
        }

        return slug;
    }
}

public static class TokenHasher
{
    public static string Sha256(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}

public static class PasswordPolicy
{
    public const string Message = "Пароль має містити щонайменше 8 символів, літеру, цифру та спецсимвол.";

    public static bool IsValid(string? password) =>
        !string.IsNullOrEmpty(password)
        && password.Length >= 8
        && password.Any(char.IsLetter)
        && password.Any(char.IsDigit)
        && password.Any(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c));
}

public static class BirthDateRules
{
    public const int MinAge = 13;

    /// <summary>null - дата коректна або не вказана; інакше - текст помилки.</summary>
    public static string? Validate(DateOnly? birthDate)
    {
        if (birthDate == null) return null;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (birthDate > today) return "Дата народження не може бути в майбутньому.";
        if (birthDate < new DateOnly(1900, 1, 1)) return "Некоректна дата народження.";
        if (birthDate > today.AddYears(-MinAge)) return $"Реєстрація доступна з {MinAge} років.";
        return null;
    }
}

public static class DateHelper
{
    public static DateTime AsUtc(DateTime d) => d.Kind switch
    {
        DateTimeKind.Utc => d,
        DateTimeKind.Local => d.ToUniversalTime(),
        _ => DateTime.SpecifyKind(d, DateTimeKind.Utc)
    };
}

public static class SearchHelper
{
    /// <summary>Екранує спецсимволи для ILIKE.</summary>
    public static string EscapeLike(string term) =>
        term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    public static List<string> Tokenize(string? query, int max = 5) =>
        (query ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Take(max)
            .ToList();
}

public static class ImageUploadHelper
{
    private static readonly string[] Allowed = { "image/jpeg", "image/png", "image/webp" };
    public const long MaxBytes = 5 * 1024 * 1024;

    public static string? Validate(IFormFile file)
    {
        if (file.Length == 0) return "Файл порожній.";
        if (file.Length > MaxBytes) return "Максимальний розмір зображення - 5 МБ.";
        if (!Allowed.Contains(file.ContentType)) return "Дозволені формати: JPEG, PNG, WEBP.";
        return null;
    }

    public static async Task<string> UploadAsync(IFileStorageService storage, IFormFile file, string folder, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return await storage.UploadAsync(stream, file.FileName, file.ContentType, folder, ct);
    }

    public static async Task TryDeleteAsync(IFileStorageService storage, string? url, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        try { await storage.DeleteAsync(url, ct); } catch { /* файл міг уже бути видалений */ }
    }
}

public static class PromoCodeRules
{
    public static string? Validate(PromoCode? promo, decimal subTotal, DateTime nowUtc)
    {
        if (promo == null || !promo.IsActive) return "Промокод не знайдено або він неактивний.";
        if (nowUtc < promo.ValidFrom || nowUtc > promo.ValidTo) return "Термін дії промокоду минув або ще не розпочався.";
        if (promo.UsageLimit != null && promo.UsedCount >= promo.UsageLimit) return "Ліміт використань промокоду вичерпано.";
        if (subTotal < promo.MinOrderAmount) return $"Мінімальна сума замовлення для цього промокоду - {promo.MinOrderAmount:0.##} грн.";
        return null;
    }

    public static decimal Discount(PromoCode promo, decimal subTotal)
    {
        var discount = Math.Round(subTotal * promo.DiscountPercent / 100m, 2);
        if (promo.MaxDiscountAmount != null) discount = Math.Min(discount, promo.MaxDiscountAmount.Value);
        return Math.Min(discount, subTotal);
    }
}

public static class ProductCache
{
    private const string VersionKey = "products:ver";

    /// <summary>Ключ з "версією" каталогу: зміна версії миттєво інвалідує всі кеші списків/пошуку/фільтрів.</summary>
    public static async Task<string> KeyAsync(ICacheService cache, string area, string suffix, CancellationToken ct)
    {
        var version = await cache.GetAsync<string>(VersionKey, ct) ?? "0";
        return $"products:{version}:{area}:{suffix}";
    }

    public static Task BumpAsync(ICacheService cache, CancellationToken ct) =>
        cache.SetAsync(VersionKey, DateTime.UtcNow.Ticks.ToString(), TimeSpan.FromDays(30), ct);
}

public static class UserModeration
{
    public static async Task BlockAsync(IApplicationDbContext db, Guid userId, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user == null || user.Role == UserRole.Admin) return;

        user.IsBlocked = true;
        await db.SaveChangesAsync(ct);
        await db.RefreshTokens
            .Where(t => t.UserId == userId && !t.IsRevoked)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsRevoked, true), ct);
    }
}

public static class EmailExtensions
{
    public static async Task TrySendAsync(this IEmailService email, ILogger logger, string to, string subject, string html, CancellationToken ct = default)
    {
        try
        {
            await email.SendEmailAsync(to, subject, html, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to send email to {Email}", to);
        }
    }
}
