using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Enums;

namespace KYIMarketplace.Domain.Entities.Orders;

/// <summary>Тариф способу доставки: ціна та поріг безкоштовної доставки. Керується адміністратором.</summary>
public class DeliveryTariff : BaseEntity
{
    public DeliveryMethod DeliveryMethod { get; set; }

    public decimal Price { get; set; }

    /// <summary>Доставка безкоштовна, якщо сума замовлення (після знижки) не менша за цей поріг. null - завжди платна.</summary>
    public decimal? FreeFrom { get; set; }

    /// <summary>Орієнтовний термін, наприклад "1-3 дні".</summary>
    public string EstimatedDaysUk { get; set; } = string.Empty;
    public string EstimatedDaysEn { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}
