# Повний проєкт (стара частина + нові контролери)

Це готовий solution: розпакуйте в нову папку і працюйте, нічого накладати не треба.

Змінено відносно вашої версії:
- Domain: UserRole (Manager -> Seller), Seller (+UserId)
- Application: +IJwtTokenGenerator, +IGoogleTokenValidator
- Infrastructure: DependencyInjection, JwtTokenGenerator, GoogleTokenValidator, DbInitializer, csproj (+Microsoft.Extensions.Http)
- API: Program.cs, appsettings*.json, GlobalUsings, Middlewares, Common/, Contracts/, Controllers/V1/**

Не змінено: решта Domain-сутностей, сервіси (Email, Redis, S3, NovaPoshta, Payment), ApplicationDbContext, Dockerfile, docker-compose.yml.

Команди:
  Усе в Docker (API + PostgreSQL + Redis):   docker compose up -d --build   -> http://localhost:8080/swagger
  Локально:                                    docker compose up -d postgres redis
                                               dotnet run --project KYIMarketplace   (ASPNETCORE_ENVIRONMENT=Development)
  Міграції (dotnet-ef підключено як локальний інструмент):
                                               dotnet tool restore
                                               dotnet ef migrations add <Name> -p KYIMarketplace.Infrastructure -s KYIMarketplace
  Міграції застосовуються автоматично під час старту API (DbInitializer).
  Налаштування для Docker - у .env (приклад: .env.example).
