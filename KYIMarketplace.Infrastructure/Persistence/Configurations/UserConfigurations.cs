using KYIMarketplace.Domain.Entities.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using static KYIMarketplace.Infrastructure.Persistence.Configurations.ConfigurationConstants;

namespace KYIMarketplace.Infrastructure.Persistence.Configurations;

public class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> b)
    {
        b.Property(u => u.Email).HasMaxLength(256).IsRequired();
        b.Property(u => u.PasswordHash).HasMaxLength(500);
        b.Property(u => u.GoogleId).HasMaxLength(100);
        b.Property(u => u.FirstName).HasMaxLength(100).IsRequired();
        b.Property(u => u.LastName).HasMaxLength(100).IsRequired();
        b.Property(u => u.PhoneNumber).HasMaxLength(20);
        b.Property(u => u.AvatarUrl).HasMaxLength(UrlLength);
        b.Property(u => u.Role).HasConversion<int>();

        // Вхід за email / телефоном / Google - значення мають бути унікальними
        b.HasIndex(u => u.Email).IsUnique();
        b.HasIndex(u => u.PhoneNumber).IsUnique().HasFilter("\"PhoneNumber\" IS NOT NULL");
        b.HasIndex(u => u.GoogleId).IsUnique().HasFilter("\"GoogleId\" IS NOT NULL");

        // Адмінка: фільтри та аналітика нових користувачів
        b.HasIndex(u => u.Role);
        b.HasIndex(u => u.CreatedAt);

        b.HasMany(u => u.Addresses).WithOne(a => a.User).HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(u => u.RefreshTokens).WithOne(t => t.User).HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class UserAddressConfiguration : IEntityTypeConfiguration<UserAddress>
{
    public void Configure(EntityTypeBuilder<UserAddress> b)
    {
        b.Property(a => a.CityRef).HasMaxLength(100).IsRequired();
        b.Property(a => a.CityName).HasMaxLength(200).IsRequired();
        b.Property(a => a.WarehouseRef).HasMaxLength(100);
        b.Property(a => a.WarehouseDescription).HasMaxLength(500);
        b.Property(a => a.StreetAddress).HasMaxLength(500);
    }
}

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        // у БД зберігається SHA-256 хеш (64 hex-символи)
        b.Property(t => t.Token).HasMaxLength(128).IsRequired();
        b.HasIndex(t => t.Token).IsUnique();
    }
}
