# Повний проєкт (стара частина + нові контролери)

Це готовий solution: розпакуйте в нову папку і працюйте, нічого накладати не треба.

Змінено відносно вашої версії:
- Domain: UserRole (Manager -> Seller), Seller (+UserId)
- Application: +IJwtTokenGenerator, +IGoogleTokenValidator
- Infrastructure: DependencyInjection, JwtTokenGenerator, GoogleTokenValidator, DbInitializer, csproj (+Microsoft.Extensions.Http)
- API: Program.cs, appsettings*.json, GlobalUsings, Middlewares, Common/, Contracts/, Controllers/V1/**

Не змінено: решта Domain-сутностей, сервіси (Email, Redis, S3, NovaPoshta, Payment), ApplicationDbContext, Dockerfile, docker-compose.yml.

Команди:  docker compose up -d
          dotnet restore && dotnet build
          dotnet ef migrations add Initial -p KYIMarketplace.Infrastructure -s KYIMarketplace
          dotnet run --project KYIMarketplace   (ASPNETCORE_ENVIRONMENT=Development)
