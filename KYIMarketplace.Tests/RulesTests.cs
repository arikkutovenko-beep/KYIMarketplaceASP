using KYIMarketplace.Common;
using KYIMarketplace.Domain.Entities.Orders;
using KYIMarketplace.Domain.Enums;

namespace KYIMarketplace.Tests;

/// <summary>Правила без бази даних.</summary>
public sealed class RulesTests
{
    [Theory]
    [InlineData("0501112233", "+380501112233")]
    [InlineData("+38 (050) 111-22-33", "+380501112233")]
    [InlineData("12345", null)]
    [InlineData("", null)]
    public void Phone_is_normalized(string raw, string? expected) => Assert.Equal(expected, PhoneHelper.Normalize(raw));

    [Theory]
    [InlineData("Passw0rd!", true)]
    [InlineData("Passw0rd", false)]  // немає спецсимволу
    [InlineData("Password!", false)] // немає цифри
    [InlineData("Pa1!", false)]      // закороткий
    public void Password_policy(string password, bool valid) => Assert.Equal(valid, PasswordPolicy.IsValid(password));

    [Theory]
    [InlineData(500, 80, 1500.0)]
    [InlineData(1999.99, 80, 0.01)]
    [InlineData(2000, 0, null)]
    public void Delivery_is_free_from_threshold(double amount, double cost, double? toFree)
    {
        var tariff = new DeliveryTariff { DeliveryMethod = DeliveryMethod.NovaPoshtaBranch, Price = 80m, FreeFrom = 2000m };
        var quote = ShippingCalculator.Quote(tariff, (decimal)amount);
        Assert.Equal((decimal)cost, quote.Cost);
        Assert.Equal((decimal?)toFree, quote.AmountToFree);
    }
}
