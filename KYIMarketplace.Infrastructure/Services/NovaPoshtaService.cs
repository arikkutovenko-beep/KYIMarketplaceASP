using System.Net.Http.Json;
using System.Text.Json.Serialization;
using KYIMarketplace.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;

namespace KYIMarketplace.Infrastructure.Services;

public class NovaPoshtaService : INovaPoshtaService
{
    private readonly HttpClient _httpClient;
    private readonly string _apiKey;

    public NovaPoshtaService(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _apiKey = configuration["NovaPoshta:ApiKey"] ?? string.Empty;
    }

    public async Task<IReadOnlyList<NovaPoshtaCityDto>> SearchCitiesAsync(string query, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            apiKey = _apiKey,
            modelName = "Address",
            calledMethod = "getCities",
            methodProperties = new { FindByString = query, Limit = "20" }
        };

        var response = await _httpClient.PostAsJsonAsync("https://api.novaposhta.ua/v2.0/json/", payload, cancellationToken);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<NpResponse<NpCityItem>>(cancellationToken);
        return result?.Data?
            .Select(x => new NovaPoshtaCityDto(x.Ref ?? string.Empty, x.Description ?? string.Empty))
            .ToList() ?? [];
    }

    public async Task<IReadOnlyList<NovaPoshtaWarehouseDto>> GetWarehousesAsync(
        string cityRef,
        string? query = null,
        CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            apiKey = _apiKey,
            modelName = "Address",
            calledMethod = "getWarehouses",
            methodProperties = new { CityRef = cityRef, FindByString = query, Limit = "50" }
        };

        var response = await _httpClient.PostAsJsonAsync("https://api.novaposhta.ua/v2.0/json/", payload, cancellationToken);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<NpResponse<NpWarehouseItem>>(cancellationToken);
        return result?.Data?
            .Select(x => new NovaPoshtaWarehouseDto(
                x.Ref ?? string.Empty,
                x.Description ?? string.Empty,
                x.Number ?? string.Empty))
            .ToList() ?? [];
    }

    private sealed class NpResponse<T>
    {
        [JsonPropertyName("data")]
        public List<T>? Data { get; set; }
    }

    private sealed class NpCityItem
    {
        [JsonPropertyName("Ref")]
        public string? Ref { get; set; }

        [JsonPropertyName("Description")]
        public string? Description { get; set; }
    }

    private sealed class NpWarehouseItem
    {
        [JsonPropertyName("Ref")]
        public string? Ref { get; set; }

        [JsonPropertyName("Description")]
        public string? Description { get; set; }

        [JsonPropertyName("Number")]
        public string? Number { get; set; }
    }
}