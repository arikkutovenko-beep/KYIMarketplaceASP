using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace KYIMarketplace.Tests;

[Collection("api")]
public sealed class CatalogTests(ApiFixture api)
{
    [Fact]
    public async Task Products_are_filtered_by_brand_slug()
    {
        await api.AddProductAsync(stock: 1, brandSlug: "alpha");
        await api.AddProductAsync(stock: 1, brandSlug: "beta");
        await api.AddProductAsync(stock: 1, brandSlug: "gamma");
        var client = api.CreateClient();

        var one = await client.GetFromJsonAsync<JsonElement>("/api/v1/products?brandSlugs=alpha");
        var two = await client.GetFromJsonAsync<JsonElement>("/api/v1/products?brandSlugs=alpha&brandSlugs=beta");

        Assert.Equal("alpha", Assert.Single(one.GetProperty("items").EnumerateArray()).GetProperty("brandName").GetString());
        Assert.Equal(2, two.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Color_filter_works_across_categories()
    {
        // у кожного товару своя категорія і своя характеристика "Колір"
        await api.AddProductAsync(stock: 1, brandSlug: "paint", color: "Silver");
        await api.AddProductAsync(stock: 1, brandSlug: "paint", color: "Silver");
        await api.AddProductAsync(stock: 1, brandSlug: "paint", color: "Red");
        var client = api.CreateClient();

        var found = await client.GetFromJsonAsync<JsonElement>("/api/v1/products?brandSlugs=paint&colors=Silver");
        var filters = await client.GetFromJsonAsync<JsonElement>("/api/v1/products/filters?q=paint");

        Assert.Equal(2, found.GetProperty("items").GetArrayLength());
        var silver = filters.GetProperty("colors").EnumerateArray().Single(c => c.GetProperty("valueEn").GetString() == "Silver");
        Assert.Equal(2, silver.GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Template_controller_is_removed() =>
        Assert.Equal(HttpStatusCode.NotFound, (await api.CreateClient().GetAsync("/WeatherForecast")).StatusCode);
}
