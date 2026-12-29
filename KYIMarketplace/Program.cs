using System.Text;
using System.Text.Json.Serialization;
using KYIMarketplace.Application;
using KYIMarketplace.Infrastructure;
using KYIMarketplace.Infrastructure.Persistence;
using KYIMarketplace.Infrastructure.Services;
using Microsoft.Extensions.FileProviders;
using KYIMarketplace.Controllers.V1;
using KYIMarketplace.Middlewares;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<CartStorage>();
builder.Services.AddSingleton<LoginGuard>();
builder.Services.AddAuthRateLimit(builder.Configuration);

builder.Services.AddControllers(o => o.Filters.Add<MessageTranslationFilter>())
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// ---------- JWT ----------
var jwt = builder.Configuration.GetSection("Jwt");
var jwtKey = jwt["Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // claims лишаються "sub", "role", "email"
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt["Issuer"] ?? "KYIMarketplace",
            ValidateAudience = true,
            ValidAudience = jwt["Audience"] ?? "KYIMarketplaceClient",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = "sub",
            RoleClaimType = "role"
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddHealthChecks();

// ---------- CORS (React frontend) ----------
var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(origins)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .WithExposedHeaders(CartStorage.HeaderName)));

// ---------- Swagger ----------
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "KYI Marketplace API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Вставте access-токен (без слова Bearer)."
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<DbInitializer>().InitializeAsync();
    await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync();

    // Після оновлення сервера в Redis можуть лишитися довідники старого формату - скидаємо їх
    var cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
    await CategoryTreeHelper.InvalidateAsync(cache, CancellationToken.None);
    foreach (var key in new[] { CategoriesController.TreeKey, BrandsController.CacheKey, BannersController.CacheKey })
        await cache.RemoveAsync(key);
    await ProductCache.BumpAsync(cache, CancellationToken.None);
}

app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Фото з локального сховища (Storage:Provider = Local)
if (!string.Equals(app.Configuration["Storage:Provider"], "S3", StringComparison.OrdinalIgnoreCase))
{
    var uploadsRoot = LocalFileStorageService.ResolveRoot(app.Configuration);
    Directory.CreateDirectory(uploadsRoot);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(uploadsRoot),
        RequestPath = LocalFileStorageService.DefaultRequestPath,
        OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "public,max-age=604800"
    });
}

app.UseHttpsRedirection();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();

/// <summary>Потрібен інтеграційним тестам (WebApplicationFactory).</summary>
public partial class Program;
