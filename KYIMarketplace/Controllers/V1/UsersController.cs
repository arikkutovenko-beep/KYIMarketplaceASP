using Microsoft.AspNetCore.Identity;

namespace KYIMarketplace.Controllers.V1;

/// <summary>Особистий кабінет: профіль, адреси, список бажань, профіль продавця.</summary>
[Authorize]
[Route("api/v1/users/me")]
public class UsersController : ApiControllerBase
{
    private readonly IApplicationDbContext _db;
    private readonly IPasswordHasher<ApplicationUser> _hasher;
    private readonly IFileStorageService _storage;

    public UsersController(IApplicationDbContext db, IPasswordHasher<ApplicationUser> hasher, IFileStorageService storage)
    {
        _db = db;
        _hasher = hasher;
        _storage = storage;
    }

    private Task<ApplicationUser?> LoadUserAsync(CancellationToken ct)
    {
        var id = CurrentUserId;
        return _db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
    }

    // ---------- Профіль ----------

    [HttpGet]
    public async Task<ActionResult<UserProfileDto>> GetProfile(CancellationToken ct)
    {
        var user = await LoadUserAsync(ct);
        if (user == null) return Fail(401, "Користувача не знайдено.");
        return await UserMapper.ToProfileAsync(_db, user, ct);
    }

    [HttpPut]
    public async Task<ActionResult<UserProfileDto>> UpdateProfile([FromBody] UpdateProfileRequest r, CancellationToken ct)
    {
        var user = await LoadUserAsync(ct);
        if (user == null) return Fail(401, "Користувача не знайдено.");

        if (!string.IsNullOrWhiteSpace(r.PhoneNumber))
        {
            var phone = PhoneHelper.Normalize(r.PhoneNumber);
            if (phone == null) return Fail(400, "Некоректний номер телефону.", "INVALID_PHONE");
            if (await _db.Users.AnyAsync(u => u.PhoneNumber == phone && u.Id != user.Id, ct))
                return Fail(409, "Цей номер телефону вже використовується.", "PHONE_TAKEN");
            user.PhoneNumber = phone;
        }

        var birthError = BirthDateRules.Validate(r.BirthDate);
        if (birthError != null) return Fail(400, birthError, "INVALID_BIRTH_DATE");

        user.FirstName = r.FirstName.Trim();
        user.LastName = r.LastName.Trim();
        user.BirthDate = r.BirthDate;
        if (r.MarketingOptIn != null) user.MarketingOptIn = r.MarketingOptIn.Value;
        await _db.SaveChangesAsync(ct);
        return await UserMapper.ToProfileAsync(_db, user, ct);
    }

    [HttpPost("avatar")]
    public async Task<ActionResult<UserProfileDto>> UploadAvatar(IFormFile file, CancellationToken ct)
    {
        var error = ImageUploadHelper.Validate(file);
        if (error != null) return Fail(400, error);

        var user = await LoadUserAsync(ct);
        if (user == null) return Fail(401, "Користувача не знайдено.");

        var oldUrl = user.AvatarUrl;
        user.AvatarUrl = await ImageUploadHelper.UploadAsync(_storage, file, "avatars", ct);
        await _db.SaveChangesAsync(ct);
        await ImageUploadHelper.TryDeleteAsync(_storage, oldUrl, ct);

        return await UserMapper.ToProfileAsync(_db, user, ct);
    }

    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest r, CancellationToken ct)
    {
        if (!PasswordPolicy.IsValid(r.NewPassword)) return Fail(400, PasswordPolicy.Message, "WEAK_PASSWORD");

        var user = await LoadUserAsync(ct);
        if (user == null) return Fail(401, "Користувача не знайдено.");

        // користувач, що зайшов лише через Google, може встановити пароль без поточного
        if (user.PasswordHash != null)
        {
            if (string.IsNullOrEmpty(r.CurrentPassword) ||
                _hasher.VerifyHashedPassword(user, user.PasswordHash, r.CurrentPassword) == PasswordVerificationResult.Failed)
                return Fail(400, "Поточний пароль невірний.", "WRONG_PASSWORD");
        }

        user.PasswordHash = _hasher.HashPassword(user, r.NewPassword);
        await _db.SaveChangesAsync(ct);

        // відкликаємо всі сесії, окрім поточного access-токена (він сам закінчиться)
        await _db.RefreshTokens.Where(t => t.UserId == user.Id && !t.IsRevoked)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsRevoked, true), ct);

        return Ok(new MessageResponse("Пароль змінено."));
    }

    // ---------- Профіль продавця ----------

    [Authorize(Roles = "Seller")]
    [HttpPut("seller")]
    public async Task<ActionResult<SellerInfoDto>> UpdateSeller([FromBody] UpdateSellerRequest r, CancellationToken ct)
    {
        var uid = CurrentUserId;
        var seller = await _db.Sellers.FirstOrDefaultAsync(s => s.UserId == uid, ct);
        if (seller == null) return Fail(404, "Профіль продавця не знайдено.");

        seller.Name = r.Name.Trim();
        seller.Description = r.Description?.Trim();

        // відхилену заявку можна виправити й подати повторно
        if (seller.Status == SellerStatus.Rejected)
        {
            seller.Status = SellerStatus.Pending;
            seller.StatusChangedAt = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
        return SellerMapper.ToInfo(seller);
    }

    [Authorize(Roles = "Seller")]
    [HttpPost("seller/logo")]
    public async Task<ActionResult<SellerInfoDto>> UploadSellerLogo(IFormFile file, CancellationToken ct)
    {
        var error = ImageUploadHelper.Validate(file);
        if (error != null) return Fail(400, error);

        var uid = CurrentUserId;
        var seller = await _db.Sellers.FirstOrDefaultAsync(s => s.UserId == uid, ct);
        if (seller == null) return Fail(404, "Профіль продавця не знайдено.");

        var old = seller.LogoUrl;
        seller.LogoUrl = await ImageUploadHelper.UploadAsync(_storage, file, "sellers", ct);
        await _db.SaveChangesAsync(ct);
        await ImageUploadHelper.TryDeleteAsync(_storage, old, ct);

        return SellerMapper.ToInfo(seller);
    }

    // ---------- Адреси доставки ----------

    [HttpGet("addresses")]
    public async Task<ActionResult<List<AddressDto>>> GetAddresses(CancellationToken ct)
    {
        var uid = CurrentUserId;
        var list = await _db.UserAddresses.AsNoTracking()
            .Where(a => a.UserId == uid)
            .OrderByDescending(a => a.IsDefault).ThenByDescending(a => a.CreatedAt)
            .ToListAsync(ct);
        return list.Select(UserMapper.ToDto).ToList();
    }

    [HttpPost("addresses")]
    public async Task<ActionResult<AddressDto>> AddAddress([FromBody] AddressRequest r, CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        var hasAny = await _db.UserAddresses.AnyAsync(a => a.UserId == uid, ct);

        var address = new UserAddress { UserId = uid };
        Apply(address, r);
        address.IsDefault = r.IsDefault || !hasAny; // перша адреса завжди за замовчуванням

        if (address.IsDefault) await ClearDefaultAsync(uid, ct);

        _db.UserAddresses.Add(address);
        await _db.SaveChangesAsync(ct);
        return StatusCode(StatusCodes.Status201Created, UserMapper.ToDto(address));
    }

    [HttpPut("addresses/{id:guid}")]
    public async Task<ActionResult<AddressDto>> UpdateAddress(Guid id, [FromBody] AddressRequest r, CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        var address = await _db.UserAddresses.FirstOrDefaultAsync(a => a.Id == id && a.UserId == uid, ct);
        if (address == null) return Fail(404, "Адресу не знайдено.");

        Apply(address, r);
        if (r.IsDefault && !address.IsDefault)
        {
            await ClearDefaultAsync(uid, ct);
            address.IsDefault = true;
        }

        await _db.SaveChangesAsync(ct);
        return UserMapper.ToDto(address);
    }

    [HttpPost("addresses/{id:guid}/default")]
    public async Task<ActionResult<AddressDto>> SetDefaultAddress(Guid id, CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        var address = await _db.UserAddresses.FirstOrDefaultAsync(a => a.Id == id && a.UserId == uid, ct);
        if (address == null) return Fail(404, "Адресу не знайдено.");

        await ClearDefaultAsync(uid, ct);
        address.IsDefault = true;
        await _db.SaveChangesAsync(ct);
        return UserMapper.ToDto(address);
    }

    [HttpDelete("addresses/{id:guid}")]
    public async Task<IActionResult> DeleteAddress(Guid id, CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        var address = await _db.UserAddresses.FirstOrDefaultAsync(a => a.Id == id && a.UserId == uid, ct);
        if (address == null) return Fail(404, "Адресу не знайдено.");

        address.IsDeleted = true;
        var wasDefault = address.IsDefault;
        address.IsDefault = false;
        await _db.SaveChangesAsync(ct);

        if (wasDefault)
        {
            var next = await _db.UserAddresses.Where(a => a.UserId == uid).OrderByDescending(a => a.CreatedAt).FirstOrDefaultAsync(ct);
            if (next != null)
            {
                next.IsDefault = true;
                await _db.SaveChangesAsync(ct);
            }
        }

        return NoContent();
    }

    private static void Apply(UserAddress a, AddressRequest r)
    {
        a.CityRef = r.CityRef.Trim();
        a.CityName = r.CityName.Trim();
        a.WarehouseRef = r.WarehouseRef?.Trim() ?? string.Empty;
        a.WarehouseDescription = r.WarehouseDescription?.Trim() ?? string.Empty;
        a.StreetAddress = r.StreetAddress?.Trim();
    }

    private async Task ClearDefaultAsync(Guid userId, CancellationToken ct)
    {
        var defaults = await _db.UserAddresses.Where(a => a.UserId == userId && a.IsDefault).ToListAsync(ct);
        foreach (var d in defaults) d.IsDefault = false;
    }

    // ---------- Нещодавно переглянуті ----------

    private const int MaxRecentlyViewed = 50;

    [HttpGet("recently-viewed")]
    public async Task<ActionResult<List<ProductListItemDto>>> GetRecentlyViewed([FromQuery] int take = 10, CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, MaxRecentlyViewed);
        var uid = CurrentUserId;
        var ids = await _db.ProductViews.AsNoTracking()
            .Where(v => v.UserId == uid && v.Product.IsActive && v.Product.Seller.Status == SellerStatus.Approved)
            .OrderByDescending(v => v.ViewedAt).Take(take).Select(v => v.ProductId).ToListAsync(ct);
        return await ProductProjections.ByIdsAsync(_db, ids, ct);
    }

    /// <summary>Фронтенд викликає, коли відкрито сторінку товару, і один раз після входу - з історією гостя.</summary>
    [HttpPost("recently-viewed")]
    public async Task<IActionResult> AddRecentlyViewed([FromBody] RecentlyViewedRequest r, CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        var requested = r.ProductIds.Distinct().ToList();
        var valid = (await _db.Products.Where(p => requested.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct)).ToHashSet();

        var views = await _db.ProductViews.Where(v => v.UserId == uid).ToListAsync(ct);
        var now = DateTime.UtcNow;
        var offset = 0;
        foreach (var productId in requested.Where(valid.Contains))
        {
            var view = views.FirstOrDefault(v => v.ProductId == productId);
            if (view == null)
            {
                view = new ProductView { UserId = uid, ProductId = productId };
                views.Add(view);
                _db.ProductViews.Add(view);
            }

            // перший у списку - найновіший
            view.ViewedAt = now.AddMilliseconds(-offset++);
        }

        foreach (var old in views.OrderByDescending(v => v.ViewedAt).Skip(MaxRecentlyViewed)) _db.ProductViews.Remove(old);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // два одночасні запити на той самий товар: перегляд уже записано іншим запитом
        }

        return NoContent();
    }

    [HttpDelete("recently-viewed")]
    public async Task<IActionResult> ClearRecentlyViewed(CancellationToken ct)
    {
        var uid = CurrentUserId;
        await _db.ProductViews.Where(v => v.UserId == uid).ExecuteDeleteAsync(ct);
        return NoContent();
    }

    // ---------- Список бажань ----------

    [HttpGet("wishlist")]
    public async Task<ActionResult<List<ProductListItemDto>>> GetWishlist(CancellationToken ct)
    {
        var uid = CurrentUserId;
        return await _db.WishlistItems.AsNoTracking()
            .Where(w => w.UserId == uid && w.Product.IsActive && w.Product.Seller.Status == SellerStatus.Approved)
            .OrderByDescending(w => w.CreatedAt)
            .Select(w => w.Product)
            .Select(ProductProjections.ListItem)
            .ToListAsync(ct);
    }

    /// <summary>Лише id товарів - для підсвічування "сердечок" у каталозі.</summary>
    [HttpGet("wishlist/ids")]
    public async Task<ActionResult<List<Guid>>> GetWishlistIds(CancellationToken ct)
    {
        var uid = CurrentUserId;
        return await _db.WishlistItems.AsNoTracking().Where(w => w.UserId == uid).Select(w => w.ProductId).ToListAsync(ct);
    }

    [HttpPost("wishlist/{productId:guid}")]
    public async Task<IActionResult> AddToWishlist(Guid productId, CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        if (!await _db.Products.AnyAsync(p => p.Id == productId && p.IsActive && p.Seller.Status == SellerStatus.Approved, ct)) return Fail(404, "Товар не знайдено.");

        if (!await _db.WishlistItems.AnyAsync(w => w.UserId == uid && w.ProductId == productId, ct))
        {
            _db.WishlistItems.Add(new WishlistItem { UserId = uid, ProductId = productId });
            await _db.SaveChangesAsync(ct);
        }

        return NoContent();
    }

    [HttpDelete("wishlist/{productId:guid}")]
    public async Task<IActionResult> RemoveFromWishlist(Guid productId, CancellationToken ct)
    {
        var uid = CurrentUserId;
        var items = await _db.WishlistItems.Where(w => w.UserId == uid && w.ProductId == productId).ToListAsync(ct);
        foreach (var i in items) _db.WishlistItems.Remove(i);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }
}
