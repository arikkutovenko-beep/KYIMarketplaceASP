using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using KYIMarketplace.Application.Common.Interfaces;
using KYIMarketplace.Domain.Entities.Users;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace KYIMarketplace.Infrastructure.Identity;

public class JwtTokenGenerator : IJwtTokenGenerator
{
    private readonly SymmetricSecurityKey _key;
    private readonly string _issuer;
    private readonly string _audience;
    private readonly int _accessMinutes;

    public JwtTokenGenerator(IConfiguration configuration)
    {
        var key = configuration["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(key) || key.Length < 32)
        {
            throw new InvalidOperationException("Jwt:Key must be configured and be at least 32 characters long.");
        }

        _key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
        _issuer = configuration["Jwt:Issuer"] ?? "KYIMarketplace";
        _audience = configuration["Jwt:Audience"] ?? "KYIMarketplaceClient";
        _accessMinutes = int.TryParse(configuration["Jwt:AccessTokenMinutes"], out var m) ? m : 30;
    }

    // Окрема audience, щоб токен з листа не можна було використати як access-токен
    private string ActionAudience => _audience + ".action";

    public (string Token, DateTime ExpiresAt) GenerateAccessToken(ApplicationUser user)
    {
        var expires = DateTime.UtcNow.AddMinutes(_accessMinutes);
        var claims = new List<Claim>
        {
            new("sub", user.Id.ToString()),
            new("email", user.Email),
            new("role", user.Role.ToString()),
            new("name", $"{user.FirstName} {user.LastName}".Trim()),
            new("jti", Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: _issuer,
            audience: _audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expires,
            signingCredentials: new SigningCredentials(_key, SecurityAlgorithms.HmacSha256));

        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    public string GenerateRefreshToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

    public string GenerateActionToken(Guid userId, string purpose, TimeSpan lifetime, string? stamp = null)
    {
        var claims = new List<Claim>
        {
            new("sub", userId.ToString()),
            new("purpose", purpose)
        };
        if (stamp != null)
        {
            claims.Add(new Claim("stamp", stamp));
        }

        var token = new JwtSecurityToken(
            issuer: _issuer,
            audience: ActionAudience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: DateTime.UtcNow.Add(lifetime),
            signingCredentials: new SigningCredentials(_key, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public (Guid UserId, string? Stamp)? ValidateActionToken(string token, string purpose)
    {
        try
        {
            new JwtSecurityTokenHandler().ValidateToken(token, new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = _issuer,
                ValidateAudience = true,
                ValidAudience = ActionAudience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = _key,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromMinutes(1)
            }, out var validated);

            var jwt = (JwtSecurityToken)validated;
            if (jwt.Claims.FirstOrDefault(c => c.Type == "purpose")?.Value != purpose)
            {
                return null;
            }

            var sub = jwt.Claims.FirstOrDefault(c => c.Type == "sub")?.Value;
            if (!Guid.TryParse(sub, out var userId))
            {
                return null;
            }

            return (userId, jwt.Claims.FirstOrDefault(c => c.Type == "stamp")?.Value);
        }
        catch
        {
            return null;
        }
    }
}
