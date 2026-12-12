using KYIMarketplace.Domain.Enums;

namespace KYIMarketplace.Domain.Entities.Users;

public class ApplicationUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = string.Empty;
    public bool EmailConfirmed { get; set; }
    public string? PasswordHash { get; set; }
    public string? GoogleId { get; set; }

    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? AvatarUrl { get; set; }

    /// <summary>Дата народження (необов'язково) - для подарунків/привітань.</summary>
    public DateOnly? BirthDate { get; set; }
    /// <summary>Згода на розсилку новинок і пропозицій для учасників.</summary>
    public bool MarketingOptIn { get; set; }
    /// <summary>Момент прийняття Умов використання та Політики конфіденційності.</summary>
    public DateTime? TermsAcceptedAt { get; set; }

    public UserRole Role { get; set; } = UserRole.Customer;
    public bool IsBlocked { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<UserAddress> Addresses { get; set; } = new List<UserAddress>();
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
}