namespace KYIMarketplace.Controllers.V1.Admin;

[Authorize(Roles = "Admin")]
[Route("api/v1/admin/users")]
public class AdminUsersController : ApiControllerBase
{
    private readonly IApplicationDbContext _db;

    public AdminUsersController(IApplicationDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<ActionResult<PaginatedList<AdminUserDto>>> List([FromQuery] AdminUserQuery f, CancellationToken ct)
    {
        var (page, size) = Paging(f.Page, f.PageSize);
        var q = _db.Users.AsNoTracking().AsQueryable();

        if (f.Role != null) q = q.Where(u => u.Role == f.Role);
        if (f.IsBlocked != null) q = q.Where(u => u.IsBlocked == f.IsBlocked);

        foreach (var term in SearchHelper.Tokenize(f.Search))
        {
            var pattern = $"%{SearchHelper.EscapeLike(term)}%";
            q = q.Where(u => EF.Functions.ILike(u.Email, pattern) || EF.Functions.ILike(u.FirstName, pattern)
                             || EF.Functions.ILike(u.LastName, pattern) || (u.PhoneNumber != null && EF.Functions.ILike(u.PhoneNumber, pattern)));
        }

        var projected = q.OrderByDescending(u => u.CreatedAt).Select(u => new
        {
            u.Id, u.Email, u.EmailConfirmed, u.FirstName, u.LastName, u.PhoneNumber, u.Role, u.IsBlocked, u.CreatedAt,
            OrdersCount = _db.Orders.Count(o => o.UserId == u.Id)
        });

        var total = await projected.CountAsync(ct);
        var rows = await projected.Skip((page - 1) * size).Take(size).ToListAsync(ct);
        var items = rows.Select(u => new AdminUserDto(u.Id, u.Email, u.EmailConfirmed, u.FirstName, u.LastName,
            u.PhoneNumber, u.Role.ToString(), u.IsBlocked, u.CreatedAt, u.OrdersCount)).ToList();

        return new PaginatedList<AdminUserDto>(items, total, page, size);
    }

    [HttpPut("{id:guid}/block")]
    public async Task<ActionResult<MessageResponse>> SetBlocked(Guid id, [FromBody] SetBlockedRequest r, CancellationToken ct)
    {
        if (id == CurrentUserId) return Fail(409, "Не можна блокувати власний акаунт.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user == null) return Fail(404, "Користувача не знайдено.");
        if (user.Role == UserRole.Admin && r.IsBlocked) return Fail(409, "Спочатку змініть роль адміністратора.");

        if (r.IsBlocked)
        {
            await UserModeration.BlockAsync(_db, id, ct); // також відкликає refresh-токени
        }
        else
        {
            user.IsBlocked = false;
            await _db.SaveChangesAsync(ct);
        }

        return new MessageResponse(r.IsBlocked ? "Користувача заблоковано." : "Користувача розблоковано.");
    }

    [HttpPut("{id:guid}/role")]
    public async Task<ActionResult<MessageResponse>> SetRole(Guid id, [FromBody] SetRoleRequest r, CancellationToken ct)
    {
        if (id == CurrentUserId) return Fail(409, "Не можна змінювати власну роль.");
        if (r.Role is not (UserRole.Customer or UserRole.Seller or UserRole.Admin)) return Fail(400, "Недопустима роль.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user == null) return Fail(404, "Користувача не знайдено.");

        user.Role = r.Role;

        if (r.Role == UserRole.Seller && !await _db.Sellers.AnyAsync(s => s.UserId == id, ct))
        {
            // роль призначає адміністратор - магазин одразу схвалений
            _db.Sellers.Add(new Seller
            {
                Name = $"{user.FirstName} {user.LastName}".Trim(),
                UserId = id,
                Status = SellerStatus.Approved,
                StatusChangedAt = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync(ct);

        // нова роль потрапить у access-токен після наступного refresh/входу
        await _db.RefreshTokens.Where(t => t.UserId == id && !t.IsRevoked)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsRevoked, true), ct);

        return new MessageResponse($"Роль змінено на {r.Role}.");
    }
}
