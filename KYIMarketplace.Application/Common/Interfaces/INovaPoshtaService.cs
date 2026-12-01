namespace KYIMarketplace.Application.Common.Interfaces;

public record NovaPoshtaCityDto(string Ref, string Description);
public record NovaPoshtaWarehouseDto(string Ref, string Description, string Number);

public interface INovaPoshtaService
{
    Task<IReadOnlyList<NovaPoshtaCityDto>> SearchCitiesAsync(string query, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<NovaPoshtaWarehouseDto>> GetWarehousesAsync(
        string cityRef,
        string? query = null,
        CancellationToken cancellationToken = default);
}