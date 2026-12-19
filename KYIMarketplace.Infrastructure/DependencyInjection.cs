using KYIMarketplace.Application.Common.Interfaces;
using KYIMarketplace.Domain.Entities.Users;
using KYIMarketplace.Infrastructure.Identity;
using KYIMarketplace.Infrastructure.Persistence;
using KYIMarketplace.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KYIMarketplace.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseNpgsql(connectionString));

        services.AddScoped<IApplicationDbContext>(provider =>
            provider.GetRequiredService<ApplicationDbContext>());

        var redisConnection = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redisConnection))
        {
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redisConnection;
                options.InstanceName = "KYIMarketplace:";
            });
        }
        else
        {
            // fallback для локальної розробки без Redis
            services.AddDistributedMemoryCache();
        }

        services.AddSingleton<ICacheService, RedisCacheService>();
        // Сховище фото: Local (диск сервера / том Docker) або S3 (будь-яке S3-сумісне сховище)
        if (string.Equals(configuration["Storage:Provider"], "S3", StringComparison.OrdinalIgnoreCase))
            services.AddSingleton<IFileStorageService, S3StorageService>();
        else
            services.AddSingleton<IFileStorageService, LocalFileStorageService>();
        services.AddScoped<IEmailService, EmailService>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddHttpClient<INovaPoshtaService, NovaPoshtaService>();
        services.AddHttpClient<IGoogleTokenValidator, GoogleTokenValidator>();

        services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddScoped<IPasswordHasher<ApplicationUser>, PasswordHasher<ApplicationUser>>();
        services.AddScoped<DbInitializer>();
        services.AddScoped<DemoDataSeeder>();

        return services;
    }
}
