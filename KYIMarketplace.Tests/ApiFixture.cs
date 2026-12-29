using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using KYIMarketplace.Domain.Entities.Catalog;
using KYIMarketplace.Domain.Enums;
using KYIMarketplace.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace KYIMarketplace.Tests;

/// <summary>Справжній API з тимчасовою базою PostgreSQL у Docker. Робоча база не використовується.</summary>
public sealed class ApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Password = "Test-pass-1!";
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();
    private readonly string _uploads = Path.Combine(Path.GetTempPath(), $"kyi-tests-{Guid.NewGuid():N}");
    private static int _counter;

    public Task InitializeAsync() => _postgres.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
        if (Directory.Exists(_uploads)) Directory.Delete(_uploads, recursive: true);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:DefaultConnection", _postgres.GetConnectionString());
        builder.UseSetting("ConnectionStrings:Redis", ""); // кеш у пам'яті
        builder.UseSetting("Jwt:Key", "tests_only_key_0123456789_0123456789_0123456789");
        builder.UseSetting("Auth:RequireConfirmedEmail", "false");
        builder.UseSetting("Auth:RequestsPerMinute", "10000");
        builder.UseSetting("Email:SmtpHost", "");
        builder.UseSetting("Seed:DemoData", "false");
        builder.UseSetting("Storage:Provider", "Local");
        builder.UseSetting("Storage:LocalPath", _uploads);
    }

    public async Task<T> DbAsync<T>(Func<ApplicationDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    /// <summary>Новий товар з одним варіантом; повертає id варіанта.</summary>
    public Task<Guid> AddProductAsync(int stock, decimal price = 100m, string? brandSlug = null, string? color = null) => DbAsync(async db =>
    {
        var n = Interlocked.Increment(ref _counter);
        var slug = brandSlug ?? $"brand-{n}";
        var brand = await db.Brands.FirstOrDefaultAsync(b => b.Slug == slug) ?? new Brand { Name = slug, Slug = slug };
        var variant = new ProductVariant { Sku = $"SKU-{n}", VariantNameUk = "Базовий", VariantNameEn = "Basic", Price = price, StockQuantity = stock, IsDefault = true };
        var category = new Category { NameUk = $"Категорія {n}", NameEn = $"Category {n}", Slug = $"category-{n}" };
        var product = new Product
        {
            NameUk = $"Товар {n}", NameEn = $"Product {n}", Slug = $"product-{n}", DescriptionUk = "-", DescriptionEn = "-", IsActive = true,
            Brand = brand,
            Category = category,
            SellerId = await db.Sellers.Where(s => s.IsOfficialPlatform).Select(s => s.Id).FirstAsync(),
            Variants = { variant }
        };
        if (color != null)
        {
            var definition = new AttributeDefinition { Category = category, NameUk = "Колір", NameEn = "Finish", IsColor = true };
            product.AttributeValues.Add(new ProductAttributeValue { AttributeDefinition = definition, ValueUk = color, ValueEn = color });
        }

        db.Products.Add(product);
        await db.SaveChangesAsync();
        return variant.Id;
    });

    public Task<int> StockAsync(Guid variantId) => DbAsync(db => db.ProductVariants.Where(v => v.Id == variantId).Select(v => v.StockQuantity).SingleAsync());

    public Task<int> SalesAsync(Guid variantId) => DbAsync(db => db.ProductVariants.Where(v => v.Id == variantId).Select(v => v.Product.SalesCount).SingleAsync());

    /// <summary>Реєструє нового покупця; повертає його пошту.</summary>
    public async Task<string> RegisterAsync()
    {
        var n = Interlocked.Increment(ref _counter);
        var email = $"buyer{n}@example.com";
        var response = await CreateClient().PostAsJsonAsync("/api/v1/auth/register", new
        {
            firstName = "Тест", lastName = "Покупець", phoneNumber = $"+38050{n:0000000}", email, password = Password, acceptTerms = true
        });
        response.EnsureSuccessStatusCode();
        return email;
    }

    public async Task<HttpClient> SignInAsync()
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { login = await RegisterAsync(), password = Password });
        var session = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("accessToken").GetString());
        return client;
    }

    public HttpClient Guest(out string cartId)
    {
        cartId = Guid.NewGuid().ToString("N");
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Cart-Id", cartId);
        return client;
    }

    public static async Task AddToCartAsync(HttpClient client, Guid variantId, int quantity) =>
        (await client.PostAsJsonAsync("/api/v1/cart/items", new { variantId, quantity })).EnsureSuccessStatusCode();

    public static Task<HttpResponseMessage> CheckoutAsync(HttpClient client) => client.PostAsJsonAsync("/api/v1/orders/checkout", new
    {
        firstName = "Тест", lastName = "Покупець", phone = "+380501112233", email = "order@example.com",
        deliveryMethod = nameof(DeliveryMethod.SelfPickup), paymentMethod = nameof(PaymentMethod.CashOnDelivery)
    });
}

[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>;
