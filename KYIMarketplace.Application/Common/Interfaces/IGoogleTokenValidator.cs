namespace KYIMarketplace.Application.Common.Interfaces;

public record GoogleUserInfo(
    string Subject,
    string Email,
    bool EmailVerified,
    string? FirstName,
    string? LastName,
    string? PictureUrl);

public interface IGoogleTokenValidator
{
    Task<GoogleUserInfo?> ValidateAsync(string idToken, CancellationToken cancellationToken = default);
}
