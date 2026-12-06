namespace KYIMarketplace.Contracts;

public record MessageResponse(string Message);

public record RegisterRequest(
    [Required, StringLength(100)] string FirstName,
    [Required, StringLength(100)] string LastName,
    [Required, Phone] string PhoneNumber,
    [Required, EmailAddress, StringLength(256)] string Email,
    [Required, StringLength(100, MinimumLength = 8)] string Password);

public record RegisterSellerRequest(
    [Required, StringLength(100)] string FirstName,
    [Required, StringLength(100)] string LastName,
    [Required, Phone] string PhoneNumber,
    [Required, EmailAddress, StringLength(256)] string Email,
    [Required, StringLength(100, MinimumLength = 8)] string Password,
    [Required, StringLength(200)] string ShopName,
    [StringLength(2000)] string? ShopDescription);

/// <summary>Login - email або номер телефону.</summary>
public record LoginRequest([Required] string Login, [Required] string Password);

public record GoogleLoginRequest([Required] string IdToken);
public record RefreshRequest([Required] string RefreshToken);
public record EmailRequest([Required, EmailAddress] string Email);
public record TokenRequest([Required] string Token);
public record ResetPasswordRequest([Required] string Token, [Required, StringLength(100, MinimumLength = 8)] string NewPassword);

public record SellerInfoDto(Guid Id, string Name, string? Description, string? LogoUrl, double Rating);

public record UserProfileDto(
    Guid Id,
    string Email,
    bool EmailConfirmed,
    string FirstName,
    string LastName,
    string? PhoneNumber,
    string? AvatarUrl,
    string Role,
    bool HasPassword,
    SellerInfoDto? Seller,
    DateTime CreatedAt);

public record AuthResponse(string AccessToken, string RefreshToken, DateTime ExpiresAt, UserProfileDto User);

// ---------- Profile ----------
public record UpdateProfileRequest(
    [Required, StringLength(100)] string FirstName,
    [Required, StringLength(100)] string LastName,
    [Phone] string? PhoneNumber);

public record ChangePasswordRequest(string? CurrentPassword, [Required, StringLength(100, MinimumLength = 8)] string NewPassword);

public record UpdateSellerRequest([Required, StringLength(200)] string Name, [StringLength(2000)] string? Description);

public record AddressRequest(
    [Required, StringLength(100)] string CityRef,
    [Required, StringLength(200)] string CityName,
    [StringLength(100)] string? WarehouseRef,
    [StringLength(500)] string? WarehouseDescription,
    [StringLength(500)] string? StreetAddress,
    bool IsDefault);

public record AddressDto(
    Guid Id,
    string CityRef,
    string CityName,
    string WarehouseRef,
    string WarehouseDescription,
    string? StreetAddress,
    bool IsDefault);
