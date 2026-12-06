using System.Text.Json;
using KYIMarketplace.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;

namespace KYIMarketplace.Infrastructure.Identity;

/// <summary>Перевіряє Google ID-токен через tokeninfo-endpoint (без додаткових NuGet-пакетів).</summary>
public class GoogleTokenValidator : IGoogleTokenValidator
{
    private readonly HttpClient _http;
    private readonly string _clientId;

    public GoogleTokenValidator(HttpClient http, IConfiguration configuration)
    {
        _http = http;
        _clientId = configuration["Google:ClientId"] ?? string.Empty;
    }

    public async Task<GoogleUserInfo?> ValidateAsync(string idToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_clientId) || string.IsNullOrWhiteSpace(idToken))
        {
            return null;
        }

        var response = await _http.GetAsync(
            $"https://oauth2.googleapis.com/tokeninfo?id_token={Uri.EscapeDataString(idToken)}",
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        using var doc = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);
        var root = doc.RootElement;

        string? Get(string name) =>
            root.TryGetProperty(name, out var v)
                ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString())
                : null;

        if (Get("aud") != _clientId)
        {
            return null;
        }

        var iss = Get("iss");
        if (iss != "accounts.google.com" && iss != "https://accounts.google.com")
        {
            return null;
        }

        var sub = Get("sub");
        var email = Get("email");
        if (string.IsNullOrEmpty(sub) || string.IsNullOrEmpty(email))
        {
            return null;
        }

        return new GoogleUserInfo(
            sub,
            email,
            string.Equals(Get("email_verified"), "true", StringComparison.OrdinalIgnoreCase),
            Get("given_name"),
            Get("family_name"),
            Get("picture"));
    }
}
