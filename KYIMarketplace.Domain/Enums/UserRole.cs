namespace KYIMarketplace.Domain.Enums;

public enum UserRole
{
    Guest = 0,
    Customer = 1,
    Seller = 2,   // було Manager: за ТЗ це "Продавець". Числове значення те саме (2).
    Admin = 3
}
