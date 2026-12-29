using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using KYIMarketplace.Application.Common.Interfaces;
using KYIMarketplace.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace KYIMarketplace.Tests;

[Collection("api")]
public sealed class AuthTests(ApiFixture api)
{
    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string login, string password) =>
        client.PostAsJsonAsync("/api/v1/auth/login", new { login, password });

    [Fact]
    public async Task Account_is_locked_after_too_many_wrong_passwords()
    {
        var email = await api.RegisterAsync();
        var client = api.CreateClient();
        for (var i = 0; i < LoginGuard.MaxFailures; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, email, "wrong")).StatusCode);

        // навіть правильний пароль не приймається, поки вхід закрито
        Assert.Equal(HttpStatusCode.TooManyRequests, (await LoginAsync(client, email, ApiFixture.Password)).StatusCode);

        // інші акаунти це не зачіпає
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, await api.RegisterAsync(), ApiFixture.Password)).StatusCode);
    }

    [Fact]
    public async Task Successful_sign_in_resets_the_counter()
    {
        var email = await api.RegisterAsync();
        var client = api.CreateClient();
        for (var round = 0; round < 2; round++)
        {
            for (var i = 0; i < LoginGuard.MaxFailures - 1; i++) await LoginAsync(client, email, "wrong");
            Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, email, ApiFixture.Password)).StatusCode);
        }
    }

    [Fact]
    public async Task Unknown_login_is_locked_the_same_way()
    {
        var client = api.CreateClient();
        for (var i = 0; i < LoginGuard.MaxFailures; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, "nobody@example.com", "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await LoginAsync(client, "nobody@example.com", "wrong")).StatusCode);
    }

    [Fact]
    public async Task Requests_from_one_address_are_limited()
    {
        using var limited = api.WithWebHostBuilder(b => b.UseSetting("Auth:RequestsPerMinute", "3"));
        var client = limited.CreateClient();
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, $"limit{i}@example.com", "wrong")).StatusCode);

        var rejected = await LoginAsync(client, "limit@example.com", "wrong");
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.Contains("TOO_MANY_REQUESTS", await rejected.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Links_from_emails_confirm_the_address_and_change_the_password()
    {
        var mail = new Mailbox();
        using var app = api.WithWebHostBuilder(b => b
            .UseSetting("Auth:RequireConfirmedEmail", "true")
            .ConfigureServices(s => s.AddSingleton<IEmailService>(mail)));
        var client = app.CreateClient();
        const string email = "links@example.com", newPassword = "Other-pass-2!";
        (await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            firstName = "Тест", lastName = "Покупець", phoneNumber = "+380670000001", email, password = ApiFixture.Password, acceptTerms = true
        })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/v1/auth/confirm-email", new { token = mail.Token("confirm-email") })).EnsureSuccessStatusCode();

        await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });
        var reset = new { token = mail.Token("reset-password"), newPassword };
        (await client.PostAsJsonAsync("/api/v1/auth/reset-password", reset)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, email, ApiFixture.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, email, newPassword)).StatusCode);
        // посилання одноразове
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/reset-password", reset)).StatusCode);
    }

    /// <summary>Замість пошти запам'ятовує останній лист.</summary>
    private sealed class Mailbox : IEmailService
    {
        private string _body = "";

        public Task SendEmailAsync(string to, string subject, string body, CancellationToken cancellationToken = default)
        {
            _body = body;
            return Task.CompletedTask;
        }

        /// <summary>Токен з посилання; адреса має збігатися з маршрутом фронтенду.</summary>
        public string Token(string page)
        {
            var match = Regex.Match(_body, $"http://localhost:5173/{page}\\?token=([^\"&<\\s]+)");
            Assert.True(match.Success, _body);
            return Uri.UnescapeDataString(match.Groups[1].Value);
        }
    }
}
