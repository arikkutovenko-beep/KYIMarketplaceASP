using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;

namespace KYIMarketplace.Controllers.V1;

[Route("api/v1/auth")]
public class AuthController : ApiControllerBase
{
    private const string ConfirmPurpose = "confirm-email";
    private const string ResetPurpose = "reset-password";

    private readonly IApplicationDbContext _db;
    private readonly IPasswordHasher<ApplicationUser> _hasher;
    private readonly IJwtTokenGenerator _jwt;
    private readonly IEmailService _email;
    private readonly IGoogleTokenValidator _google;
    private readonly IConfiguration _cfg;
    private readonly ILogger<AuthController> _logger;
    private readonly LoginGuard _guard;

    public AuthController(
        IApplicationDbContext db,
        IPasswordHasher<ApplicationUser> hasher,
        IJwtTokenGenerator jwt,
        IEmailService email,
        IGoogleTokenValidator google,
        IConfiguration cfg,
        ILogger<AuthController> logger,
        LoginGuard guard)
    {
        _guard = guard;
        _db = db;
        _hasher = hasher;
        _jwt = jwt;
        _email = email;
        _google = google;
        _cfg = cfg;
        _logger = logger;
    }

    private bool RequireConfirmedEmail => _cfg.GetValue("Auth:RequireConfirmedEmail", true);

    // ---------- Реєстрація ----------

    [EnableRateLimiting(AuthRateLimit.Policy)]
    [HttpPost("register")]
    public Task<IActionResult> Register([FromBody] RegisterRequest r, CancellationToken ct) =>
        RegisterInternalAsync(r.FirstName, r.LastName, r.PhoneNumber, r.Email, r.Password, UserRole.Customer, null, null,
            r.BirthDate, r.MarketingOptIn, r.AcceptTerms, ct);

    [EnableRateLimiting(AuthRateLimit.Policy)]
    [HttpPost("register-seller")]
    public Task<IActionResult> RegisterSeller([FromBody] RegisterSellerRequest r, CancellationToken ct) =>
        RegisterInternalAsync(r.FirstName, r.LastName, r.PhoneNumber, r.Email, r.Password, UserRole.Seller, r.ShopName, r.ShopDescription,
            r.BirthDate, r.MarketingOptIn, r.AcceptTerms, ct);

    private async Task<IActionResult> RegisterInternalAsync(
        string firstName, string lastName, string phoneRaw, string emailRaw, string password,
        UserRole role, string? shopName, string? shopDescription,
        DateOnly? birthDate, bool marketingOptIn, bool acceptTerms, CancellationToken ct)
    {
        if (!acceptTerms)
            return Fail(400, "Потрібно прийняти Умови використання та Політику конфіденційності.", "TERMS_NOT_ACCEPTED");

        var birthError = BirthDateRules.Validate(birthDate);
        if (birthError != null) return Fail(400, birthError, "INVALID_BIRTH_DATE");

        var email = emailRaw.Trim().ToLowerInvariant();
        if (!PasswordPolicy.IsValid(password)) return Fail(400, PasswordPolicy.Message, "WEAK_PASSWORD");

        var phone = PhoneHelper.Normalize(phoneRaw);
        if (phone == null) return Fail(400, "Некоректний номер телефону.", "INVALID_PHONE");

        if (await _db.Users.AnyAsync(u => u.Email == email, ct))
            return Fail(409, "Користувач з такою електронною поштою вже існує.", "EMAIL_TAKEN");
        if (await _db.Users.AnyAsync(u => u.PhoneNumber == phone, ct))
            return Fail(409, "Користувач з таким номером телефону вже існує.", "PHONE_TAKEN");

        var user = new ApplicationUser
        {
            Email = email,
            FirstName = firstName.Trim(),
            LastName = lastName.Trim(),
            PhoneNumber = phone,
            Role = role,
            EmailConfirmed = !RequireConfirmedEmail,
            BirthDate = birthDate,
            MarketingOptIn = marketingOptIn,
            TermsAcceptedAt = DateTime.UtcNow
        };
        user.PasswordHash = _hasher.HashPassword(user, password);
        _db.Users.Add(user);

        if (role == UserRole.Seller)
        {
            // новий магазин чекає на схвалення адміністратором (до того товари не публікуються)
            _db.Sellers.Add(new Seller
            {
                Name = shopName!.Trim(),
                Description = shopDescription?.Trim(),
                UserId = user.Id,
                Status = SellerStatus.Pending,
                StatusChangedAt = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync(ct);
        if (!user.EmailConfirmed) await SendConfirmationAsync(user, ct);

        var message = user.EmailConfirmed
            ? "Реєстрація успішна."
            : "Реєстрація успішна. Перевірте пошту, щоб підтвердити електронну адресу.";
        if (role == UserRole.Seller) message += " Магазин почне працювати після перевірки адміністратором.";

        return StatusCode(StatusCodes.Status201Created, new MessageResponse(message));
    }

    // ---------- Підтвердження пошти ----------

    [HttpPost("confirm-email")]
    public async Task<IActionResult> ConfirmEmail([FromBody] TokenRequest r, CancellationToken ct)
    {
        var data = _jwt.ValidateActionToken(r.Token, ConfirmPurpose);
        if (data == null) return Fail(400, "Посилання недійсне або термін його дії минув.", "INVALID_TOKEN");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == data.Value.UserId, ct);
        if (user == null) return Fail(400, "Посилання недійсне.", "INVALID_TOKEN");

        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            await _db.SaveChangesAsync(ct);
        }

        return Ok(new MessageResponse("Електронну пошту підтверджено."));
    }

    [EnableRateLimiting(AuthRateLimit.Policy)]
    [HttpPost("resend-confirmation")]
    public async Task<IActionResult> ResendConfirmation([FromBody] EmailRequest r, CancellationToken ct)
    {
        var email = r.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is { EmailConfirmed: false, IsBlocked: false }) await SendConfirmationAsync(user, ct);

        // завжди однакова відповідь - щоб не розкривати, чи існує акаунт
        return Ok(new MessageResponse("Якщо акаунт існує, лист надіслано."));
    }

    // ---------- Вхід ----------

    [EnableRateLimiting(AuthRateLimit.Policy)]
    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest r, CancellationToken ct)
    {
        var user = await FindByLoginAsync(r.Login, ct);

        var attempts = LoginGuard.KeyFor(user?.Id, r.Login);
        if (await _guard.IsLockedAsync(attempts, ct))
            return Fail(429, "Забагато невдалих спроб входу. Спробуйте через 15 хвилин.", "LOGIN_LOCKED");

        var verify = user?.PasswordHash == null
            ? PasswordVerificationResult.Failed
            : _hasher.VerifyHashedPassword(user, user.PasswordHash, r.Password);
        if (user == null || verify == PasswordVerificationResult.Failed)
        {
            await _guard.FailedAsync(attempts, ct);
            return Fail(401, "Невірний логін або пароль.", "INVALID_CREDENTIALS");
        }

        await _guard.ResetAsync(attempts, ct);
        if (verify == PasswordVerificationResult.SuccessRehashNeeded) user.PasswordHash = _hasher.HashPassword(user, r.Password);

        if (user.IsBlocked) return Fail(403, "Акаунт заблоковано.", "USER_BLOCKED");
        if (!user.EmailConfirmed && RequireConfirmedEmail)
            return Fail(403, "Підтвердіть електронну пошту, щоб увійти.", "EMAIL_NOT_CONFIRMED");

        return await IssueTokensAsync(user, ct);
    }

    [EnableRateLimiting(AuthRateLimit.Policy)]
    [HttpPost("google")]
    public async Task<ActionResult<AuthResponse>> GoogleLogin([FromBody] GoogleLoginRequest r, CancellationToken ct)
    {
        var info = await _google.ValidateAsync(r.IdToken, ct);
        if (info == null || !info.EmailVerified) return Fail(401, "Google-токен недійсний.", "INVALID_GOOGLE_TOKEN");

        var email = info.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.GoogleId == info.Subject, ct)
                   ?? await _db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);

        if (user == null)
        {
            user = new ApplicationUser
            {
                Email = email,
                EmailConfirmed = true,
                GoogleId = info.Subject,
                FirstName = info.FirstName ?? email.Split('@')[0],
                LastName = info.LastName ?? string.Empty,
                AvatarUrl = info.PictureUrl,
                Role = UserRole.Customer,
                MarketingOptIn = r.MarketingOptIn,
                TermsAcceptedAt = r.AcceptTerms ? DateTime.UtcNow : null
            };
            _db.Users.Add(user);
        }
        else
        {
            if (user.IsBlocked) return Fail(403, "Акаунт заблоковано.", "USER_BLOCKED");
            user.GoogleId ??= info.Subject;
            user.EmailConfirmed = true;
            user.AvatarUrl ??= info.PictureUrl;
        }

        await _db.SaveChangesAsync(ct);
        return await IssueTokensAsync(user, ct);
    }

    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResponse>> Refresh([FromBody] RefreshRequest r, CancellationToken ct)
    {
        var hash = TokenHasher.Sha256(r.RefreshToken);
        var token = await _db.RefreshTokens.Include(t => t.User).FirstOrDefaultAsync(t => t.Token == hash, ct);
        if (token == null) return Fail(401, "Refresh-токен недійсний.", "INVALID_REFRESH_TOKEN");

        if (token.IsRevoked)
        {
            // повторне використання відкликаного токена - вважаємо компрометацією, відкликаємо всі
            await RevokeAllAsync(token.UserId, ct);
            return Fail(401, "Refresh-токен недійсний.", "INVALID_REFRESH_TOKEN");
        }

        if (token.ExpiresAt < DateTime.UtcNow) return Fail(401, "Термін дії сесії минув.", "REFRESH_TOKEN_EXPIRED");
        if (token.User.IsBlocked) return Fail(403, "Акаунт заблоковано.", "USER_BLOCKED");

        token.IsRevoked = true; // ротація
        return await IssueTokensAsync(token.User, ct);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] RefreshRequest r, CancellationToken ct)
    {
        var hash = TokenHasher.Sha256(r.RefreshToken);
        var token = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.Token == hash, ct);
        if (token != null && !token.IsRevoked)
        {
            token.IsRevoked = true;
            await _db.SaveChangesAsync(ct);
        }

        return NoContent();
    }

    // ---------- Пароль ----------

    /// <summary>У полі email можна передати й номер телефону - лист прийде на пошту, вказану в акаунті.</summary>
    [EnableRateLimiting(AuthRateLimit.Policy)]
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest r, CancellationToken ct)
    {
        var user = await FindByLoginAsync(r.Email, ct);

        if (user is { IsBlocked: false })
        {
            // stamp прив'язує токен до поточного пароля - після зміни пароля старе посилання перестає працювати
            var token = _jwt.GenerateActionToken(user.Id, ResetPurpose, TimeSpan.FromHours(1), Stamp(user));
            var link = $"{FrontendUrl(_cfg)}/reset-password?token={Uri.EscapeDataString(token)}";
            await _email.TrySendAsync(_logger, user.Email, "Скидання пароля - KYI Marketplace",
                EmailTemplates.ResetPassword(user.FirstName, link), ct);
        }

        return Ok(new MessageResponse("Якщо акаунт існує, інструкцію надіслано на пошту."));
    }

    [EnableRateLimiting(AuthRateLimit.Policy)]
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest r, CancellationToken ct)
    {
        if (!PasswordPolicy.IsValid(r.NewPassword)) return Fail(400, PasswordPolicy.Message, "WEAK_PASSWORD");

        var data = _jwt.ValidateActionToken(r.Token, ResetPurpose);
        if (data == null) return Fail(400, "Посилання недійсне або термін його дії минув.", "INVALID_TOKEN");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == data.Value.UserId, ct);
        if (user == null || data.Value.Stamp != Stamp(user)) return Fail(400, "Посилання недійсне.", "INVALID_TOKEN");

        user.PasswordHash = _hasher.HashPassword(user, r.NewPassword);
        user.EmailConfirmed = true; // володіння поштою підтверджено
        await _db.SaveChangesAsync(ct);
        await RevokeAllAsync(user.Id, ct);
        await _guard.ResetAsync(LoginGuard.KeyFor(user.Id, user.Email), ct); // новий пароль - нові спроби

        return Ok(new MessageResponse("Пароль змінено. Увійдіть з новим паролем."));
    }

    // ---------- helpers ----------

    /// <summary>Користувач за email або номером телефону.</summary>
    private async Task<ApplicationUser?> FindByLoginAsync(string raw, CancellationToken ct)
    {
        var login = raw.Trim();
        if (login.Contains('@'))
        {
            var email = login.ToLowerInvariant();
            return await _db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        }

        var phone = PhoneHelper.Normalize(login);
        return phone == null ? null : await _db.Users.FirstOrDefaultAsync(u => u.PhoneNumber == phone, ct);
    }

    private static string Stamp(ApplicationUser user) => TokenHasher.Sha256(user.PasswordHash ?? string.Empty)[..16];

    private async Task SendConfirmationAsync(ApplicationUser user, CancellationToken ct)
    {
        var token = _jwt.GenerateActionToken(user.Id, ConfirmPurpose, TimeSpan.FromDays(2));
        var link = $"{FrontendUrl(_cfg)}/confirm-email?token={Uri.EscapeDataString(token)}";
        await _email.TrySendAsync(_logger, user.Email, "Підтвердження пошти - KYI Marketplace",
            EmailTemplates.ConfirmEmail(user.FirstName, link), ct);
    }

    private Task RevokeAllAsync(Guid userId, CancellationToken ct) =>
        _db.RefreshTokens.Where(t => t.UserId == userId && !t.IsRevoked)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsRevoked, true), ct);

    private async Task<AuthResponse> IssueTokensAsync(ApplicationUser user, CancellationToken ct)
    {
        var (access, expires) = _jwt.GenerateAccessToken(user);
        var refreshRaw = _jwt.GenerateRefreshToken();
        var days = _cfg.GetValue("Jwt:RefreshTokenDays", 30);

        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            Token = TokenHasher.Sha256(refreshRaw),
            ExpiresAt = DateTime.UtcNow.AddDays(days)
        });
        await _db.SaveChangesAsync(ct);

        // чистимо протухлі/відкликані токени цього користувача
        var now = DateTime.UtcNow;
        await _db.RefreshTokens
            .Where(t => t.UserId == user.Id && (t.IsRevoked || t.ExpiresAt < now))
            .ExecuteDeleteAsync(ct);

        return new AuthResponse(access, refreshRaw, expires, await UserMapper.ToProfileAsync(_db, user, ct));
    }
}
