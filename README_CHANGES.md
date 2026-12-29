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

## Оновлення під нову Figma (19.12.2026)

Нові або змінені адреси (усі під /api/v1):
- Головна: `GET /banners?placement=Hero|Promo|Collection|Wide|Search`, `GET /categories/popular`, `GET /brands?featured=true`,
  `GET /products/recommended?ids=...`, `GET /products/batch?ids=...` (переглянуті товари гостя),
  `GET|POST|DELETE /users/me/recently-viewed`, `POST /newsletter/subscribe`, `POST /newsletter/unsubscribe`.
- Пошук: у `GET /products` додано `categoryIds` (кілька), `freeDelivery`; у картці - `defaultVariantId`, `badges`, `stockQuantity`, короткий опис.
  `GET /products/filters` повертає `priceHistogram` і кольори (`isColor`, `colorHex`). Також `GET /products/related-searches`, `GET /products/compare?ids=...`.
- Кошик: `POST /cart/items/{variantId}/save-for-later`, `POST /cart/saved/{variantId}/move-to-cart`, `DELETE /cart/saved/{variantId}`,
  `POST /cart/summary`, `GET /cart/recommendations`; у checkout - `giftWrap`, `note`. Ціна пакування: `Cart:GiftWrapPrice`.
- Пароль: 8+ символів, літера, цифра і спецсимвол. `POST /auth/forgot-password` приймає email або телефон.
- Мова повідомлень: заголовок `Accept-Language` (uk / en) або `?lang=en`.
- Демо-каталог: `Seed:DemoData` (у Docker - `SEED_DEMO_DATA`), створюється лише в порожній базі. Промокод `KYI10`.

## Каталог, кошик, захист і надійність (25.12.2026)

- `GET /products`: додано `brandSlugs` і `colors` (назва кольору англійською, працює для всіх категорій разом). У `GET /products/filters` - `colors`, `slug` бренду, `onSale=true`.
- Кошик: у рядку є `colorHex`.
- Вхід: після 5 невдалих спроб акаунт закрито на 15 хвилин (429, `LOGIN_LOCKED`). Адреси входу, реєстрації та пароля обмежено за IP:
  `Auth:RequestsPerMinute`, типово 20 (429, `TOO_MANY_REQUESTS`).
- Замовлення: оформлення, скасування і зміна статусу виконуються однією транзакцією.
- Адреса сайту в листах типово `http://localhost:5173` (`FRONTEND_URL`).
- Видалено шаблонний `WeatherForecastController`.
- Тести: `dotnet test` (потрібен запущений Docker, створюється тимчасова база).
