namespace KYIMarketplace.Domain.Enums;

/// <summary>Статус магазину продавця. Продавати можна лише в статусі Approved.</summary>
public enum SellerStatus
{
    Pending = 0,   // заявка очікує розгляду адміністратором
    Approved = 1,  // магазин схвалено
    Rejected = 2,  // заявку відхилено (продавець може виправити профіль і подати повторно)
    Blocked = 3    // магазин заблоковано адміністратором
}
