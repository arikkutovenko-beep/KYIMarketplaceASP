using KYIMarketplace.Domain.Entities.Users;

namespace KYIMarketplace.Application.Common.Interfaces;

public interface IJwtTokenGenerator
{
    (string Token, DateTime ExpiresAt) GenerateAccessToken(ApplicationUser user);

    /// <summary>Випадковий refresh-токен (у БД зберігається лише його хеш).</summary>
    string GenerateRefreshToken();

    /// <summary>Одноразові токени для листів (підтвердження пошти, скидання пароля).</summary>
    string GenerateActionToken(Guid userId, string purpose, TimeSpan lifetime, string? stamp = null);

    (Guid UserId, string? Stamp)? ValidateActionToken(string token, string purpose);
}
