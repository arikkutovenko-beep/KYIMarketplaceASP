using KYIMarketplace.Domain.Entities.Catalog;
using KYIMarketplace.Domain.Entities.Users;
using KYIMarketplace.Domain.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace KYIMarketplace.Infrastructure.Persistence;

public class DbInitializer
{
    private readonly ApplicationDbContext _db;
    private readonly IPasswordHasher<ApplicationUser> _hasher;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DbInitializer> _logger;

    public DbInitializer(
        ApplicationDbContext db,
        IPasswordHasher<ApplicationUser> hasher,
        IConfiguration configuration,
        ILogger<DbInitializer> logger)
    {
        _db = db;
        _hasher = hasher;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task InitializeAsync()
    {
        // Якщо міграцій ще немає (dotnet ef migrations add Initial) - створюємо схему напряму
        if (_db.Database.GetMigrations().Any())
        {
            await _db.Database.MigrateAsync();
        }
        else
        {
            await _db.Database.EnsureCreatedAsync();
        }

        await SeedAdminAsync();
        await SeedOfficialSellerAsync();
    }

    private async Task SeedAdminAsync()
    {
        var email = (_configuration["Seed:AdminEmail"] ?? "admin@kyimarketplace.local").Trim().ToLowerInvariant();
        var password = _configuration["Seed:AdminPassword"];

        if (string.IsNullOrWhiteSpace(password))
        {
            _logger.LogWarning("Seed:AdminPassword is not configured - admin user was not created.");
            return;
        }

        if (await _db.Users.AnyAsync(u => u.Email == email))
        {
            return;
        }

        var admin = new ApplicationUser
        {
            Email = email,
            EmailConfirmed = true,
            FirstName = "Admin",
            LastName = "KYI",
            Role = UserRole.Admin
        };
        admin.PasswordHash = _hasher.HashPassword(admin, password);

        _db.Users.Add(admin);
        await _db.SaveChangesAsync();
    }

    private async Task SeedOfficialSellerAsync()
    {
        if (await _db.Sellers.AnyAsync(s => s.IsOfficialPlatform))
        {
            return;
        }

        _db.Sellers.Add(new Seller
        {
            Name = "KYI Marketplace",
            Description = "Офіційний продавець платформи",
            IsOfficialPlatform = true,
            Rating = 5
        });
        await _db.SaveChangesAsync();
    }
}
