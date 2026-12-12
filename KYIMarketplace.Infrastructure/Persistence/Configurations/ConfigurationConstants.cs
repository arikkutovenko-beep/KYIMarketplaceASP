namespace KYIMarketplace.Infrastructure.Persistence.Configurations;

internal static class ConfigurationConstants
{
    /// <summary>
    /// Фільтр для унікальних індексів на сутностях з м'яким видаленням:
    /// видалений запис не блокує повторне використання значення (slug, артикул, код тощо).
    /// </summary>
    public const string NotDeleted = "\"IsDeleted\" = false";

    /// <summary>Гроші: numeric(18,2).</summary>
    public const int MoneyPrecision = 18;
    public const int MoneyScale = 2;

    public const int UrlLength = 1000;
}
