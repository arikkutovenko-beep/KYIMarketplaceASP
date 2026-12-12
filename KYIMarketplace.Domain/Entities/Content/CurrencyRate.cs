using KYIMarketplace.Domain.Common;

namespace KYIMarketplace.Domain.Entities.Content;

/// <summary>
/// Валюта відображення цін. Усі ціни в БД зберігаються в базовій валюті (UAH);
/// для інших валют ціна = ціна в UAH / RateToBase.
/// </summary>
public class CurrencyRate : BaseEntity
{
    public string Code { get; set; } = string.Empty;      // ISO 4217: UAH, USD
    public string Symbol { get; set; } = string.Empty;    // ₴, $
    public string NameUk { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;

    /// <summary>Скільки базової валюти (UAH) коштує 1 одиниця цієї валюти. Для UAH = 1.</summary>
    public decimal RateToBase { get; set; } = 1m;

    public bool IsBase { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}
