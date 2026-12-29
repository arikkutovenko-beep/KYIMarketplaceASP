using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace KYIMarketplace.Common;

/// <summary>
/// Захист від підбору пароля: після MaxFailures невдалих спроб вхід в акаунт закрито на LockTime.
/// Лічильник ведеться і для неіснуючих логінів - відповідь не показує, чи є такий акаунт.
/// </summary>
public sealed class LoginGuard
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan LockTime = TimeSpan.FromMinutes(15);

    private readonly ICacheService _cache;

    public LoginGuard(ICacheService cache) => _cache = cache;

    /// <summary>Один лічильник на акаунт, навіть якщо входять то за поштою, то за телефоном.</summary>
    public static string KeyFor(Guid? userId, string login) =>
        $"login:fail:{userId?.ToString("N") ?? TokenHasher.Sha256(login.Trim().ToLowerInvariant())}";

    public async Task<bool> IsLockedAsync(string key, CancellationToken ct) => await _cache.GetAsync<int>(key, ct) >= MaxFailures;

    public async Task FailedAsync(string key, CancellationToken ct) =>
        await _cache.SetAsync(key, await _cache.GetAsync<int>(key, ct) + 1, LockTime, ct);

    public Task ResetAsync(string key, CancellationToken ct) => _cache.RemoveAsync(key, ct);
}

/// <summary>Обмеження частоти запитів з однієї IP-адреси (окремо для кожного методу /auth).</summary>
public static class AuthRateLimit
{
    public const string Policy = "auth";
    private const int DefaultPerMinute = 20;

    public static IServiceCollection AddAuthRateLimit(this IServiceCollection services, IConfiguration cfg)
    {
        var perMinute = cfg.GetValue("Auth:RequestsPerMinute", DefaultPerMinute);
        return services.AddRateLimiter(options =>
        {
            options.AddPolicy(Policy, context => RateLimitPartition.GetFixedWindowLimiter(
                $"{context.Connection.RemoteIpAddress}|{context.Request.Path.Value?.ToLowerInvariant()}",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1) }));

            options.OnRejected = async (rejected, ct) =>
            {
                var response = rejected.HttpContext.Response;
                response.StatusCode = StatusCodes.Status429TooManyRequests;
                if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();

                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = "Too Many Requests",
                    Detail = MessageTranslator.ForRequest(rejected.HttpContext, "Забагато запитів. Спробуйте за хвилину.")
                };
                problem.Extensions["code"] = "TOO_MANY_REQUESTS";
                await response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", ct);
            };
        });
    }
}
