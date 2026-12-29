using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace KYIMarketplace.Tests;

[Collection("api")]
public sealed class OrderTests(ApiFixture api)
{
    [Fact]
    public async Task Checkout_saves_order_and_updates_stock_sales_and_cart()
    {
        var variant = await api.AddProductAsync(stock: 5, price: 100m);
        var client = await api.SignInAsync();
        await ApiFixture.AddToCartAsync(client, variant, 2);

        var response = await ApiFixture.CheckoutAsync(client);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(200m, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("totalAmount").GetDecimal());
        Assert.Equal(3, await api.StockAsync(variant));
        Assert.Equal(2, await api.SalesAsync(variant));
        var cart = await client.GetFromJsonAsync<JsonElement>("/api/v1/cart");
        Assert.Equal(0, cart.GetProperty("totalQuantity").GetInt32());
    }

    [Fact]
    public async Task Failed_checkout_changes_nothing()
    {
        // замовлення не збережеться (тригер у базі повертає помилку), хоча склад до цього моменту вже зменшено
        var variant = await api.AddProductAsync(stock: 5);
        await api.DbAsync(db => db.Database.ExecuteSqlRawAsync(
            "CREATE FUNCTION fail_order() RETURNS trigger AS $$ BEGIN IF NEW.\"CustomerNote\" = 'FAIL' THEN RAISE EXCEPTION 'test'; END IF; RETURN NEW; END $$ LANGUAGE plpgsql; " +
            "CREATE TRIGGER fail_order BEFORE INSERT ON \"Orders\" FOR EACH ROW EXECUTE FUNCTION fail_order();"));
        var client = await api.SignInAsync();
        await ApiFixture.AddToCartAsync(client, variant, 2);

        var response = await client.PostAsJsonAsync("/api/v1/orders/checkout", new
        {
            firstName = "Тест", lastName = "Покупець", phone = "+380501112233", email = "order@example.com",
            deliveryMethod = "SelfPickup", paymentMethod = "CashOnDelivery", note = "FAIL"
        });

        Assert.False(response.IsSuccessStatusCode);
        Assert.Equal(5, await api.StockAsync(variant));
        Assert.Equal(0, await api.SalesAsync(variant));
        var cart = await client.GetFromJsonAsync<JsonElement>("/api/v1/cart");
        Assert.Equal(2, cart.GetProperty("totalQuantity").GetInt32());
    }

    [Fact]
    public async Task Last_item_is_sold_only_once()
    {
        var variant = await api.AddProductAsync(stock: 1);
        var buyers = new List<HttpClient>();
        for (var i = 0; i < 8; i++)
        {
            var guest = api.Guest(out _);
            await ApiFixture.AddToCartAsync(guest, variant, 1);
            buyers.Add(guest);
        }

        var responses = await Task.WhenAll(buyers.Select(ApiFixture.CheckoutAsync));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(0, await api.StockAsync(variant));
        Assert.Equal(1, await api.SalesAsync(variant));
    }

    [Fact]
    public async Task Simultaneous_cancels_return_stock_once()
    {
        var variant = await api.AddProductAsync(stock: 5);
        var client = await api.SignInAsync();
        await ApiFixture.AddToCartAsync(client, variant, 2);
        var order = await (await ApiFixture.CheckoutAsync(client)).Content.ReadFromJsonAsync<JsonElement>();
        var url = $"/api/v1/orders/{order.GetProperty("orderId").GetGuid()}/cancel";

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => client.PostAsync(url, null)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(5, await api.StockAsync(variant));
        Assert.Equal(0, await api.SalesAsync(variant));
    }

    [Fact]
    public async Task Guest_cart_moves_to_account_after_sign_in()
    {
        var variant = await api.AddProductAsync(stock: 5);
        var guest = api.Guest(out var cartId);
        await ApiFixture.AddToCartAsync(guest, variant, 3);

        var client = await api.SignInAsync();
        client.DefaultRequestHeaders.Add("X-Cart-Id", cartId);
        var merged = await (await client.PostAsync("/api/v1/cart/merge", null)).Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(3, merged.GetProperty("totalQuantity").GetInt32());
        var left = await guest.GetFromJsonAsync<JsonElement>("/api/v1/cart");
        Assert.Equal(0, left.GetProperty("totalQuantity").GetInt32());
    }
}
