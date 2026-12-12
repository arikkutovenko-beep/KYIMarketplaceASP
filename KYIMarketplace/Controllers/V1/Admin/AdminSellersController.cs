namespace KYIMarketplace.Controllers.V1.Admin;

/// <summary>
/// Модерація магазинів: новий продавець потрапляє в статус Pending і не може продавати,
/// доки адміністратор не схвалить магазин. Адмін також може відхилити заявку або заблокувати магазин.
/// </summary>
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/sellers")]
public class AdminSellersController : ApiControllerBase
{
    private readonly IApplicationDbContext _db;
    private readonly ICacheService _cache;
    private readonly IEmailService _email;
    private readonly IConfiguration _cfg;
    private readonly ILogger<AdminSellersController> _logger;

    public AdminSellersController(
        IApplicationDbContext db,
        ICacheService cache,
        IEmailService email,
        IConfiguration cfg,
        ILogger<AdminSellersController> logger)
    {
        _db = db;
        _cache = cache;
        _email = email;
        _cfg = cfg;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<PaginatedList<AdminSellerListItemDto>>> List([FromQuery] AdminSellerQuery f, CancellationToken ct)
    {
        var (page, size) = Paging(f.Page, f.PageSize);
        var q = _db.Sellers.AsNoTracking().AsQueryable();

        if (f.Status != null) q = q.Where(s => s.Status == f.Status);

        foreach (var term in SearchHelper.Tokenize(f.Search))
        {
            var pattern = $"%{SearchHelper.EscapeLike(term)}%";
            q = q.Where(s => EF.Functions.ILike(s.Name, pattern)
                             || (s.User != null && (EF.Functions.ILike(s.User.Email, pattern)
                                                    || EF.Functions.ILike(s.User.LastName, pattern)
                                                    || (s.User.PhoneNumber != null && EF.Functions.ILike(s.User.PhoneNumber, pattern)))));
        }

        // заявки, що чекають на розгляд, - першими
        var projected = q
            .OrderBy(s => s.Status == SellerStatus.Pending ? 0 : 1)
            .ThenByDescending(s => s.CreatedAt)
            .Select(s => new AdminSellerListItemDto(
                s.Id, s.Name, s.LogoUrl, s.Status, s.StatusReason, s.StatusChangedAt, s.IsOfficialPlatform, s.Rating,
                s.UserId,
                s.User != null ? s.User.Email : null,
                s.User != null ? (s.User.FirstName + " " + s.User.LastName).Trim() : null,
                s.User != null ? s.User.PhoneNumber : null,
                s.User != null && s.User.EmailConfirmed,
                s.Products.Count(),
                s.CreatedAt));

        return await PaginatedList<AdminSellerListItemDto>.CreateAsync(projected, page, size, ct);
    }

    /// <summary>Кількість магазинів за статусами (лічильник заявок для меню адмінки).</summary>
    [HttpGet("summary")]
    public async Task<ActionResult<List<SellerStatusCountDto>>> Summary(CancellationToken ct)
    {
        var counts = await _db.Sellers.AsNoTracking()
            .GroupBy(s => s.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        return Enum.GetValues<SellerStatus>()
            .Select(st => new SellerStatusCountDto(st, counts.FirstOrDefault(c => c.Status == st)?.Count ?? 0))
            .ToList();
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<AdminSellerDto>> Get(Guid id, CancellationToken ct)
    {
        var dto = await LoadDtoAsync(id, ct);
        return dto == null ? Fail(404, "Магазин не знайдено.") : dto;
    }

    [HttpPut("{id:guid}/approve")]
    public Task<ActionResult<AdminSellerDto>> Approve(Guid id, [FromBody] SellerDecisionRequest? r, CancellationToken ct) =>
        ChangeStatusAsync(id, SellerStatus.Approved, r?.Reason, ct);

    [HttpPut("{id:guid}/reject")]
    public Task<ActionResult<AdminSellerDto>> Reject(Guid id, [FromBody] SellerDecisionRequest r, CancellationToken ct) =>
        ChangeStatusAsync(id, SellerStatus.Rejected, r.Reason, ct);

    [HttpPut("{id:guid}/block")]
    public Task<ActionResult<AdminSellerDto>> Block(Guid id, [FromBody] SellerDecisionRequest r, CancellationToken ct) =>
        ChangeStatusAsync(id, SellerStatus.Blocked, r.Reason, ct);

    /// <summary>Розблокування - магазин повертається в статус Approved.</summary>
    [HttpPut("{id:guid}/unblock")]
    public Task<ActionResult<AdminSellerDto>> Unblock(Guid id, CancellationToken ct) =>
        ChangeStatusAsync(id, SellerStatus.Approved, null, ct, requireCurrent: SellerStatus.Blocked);

    // ---------- helpers ----------

    private async Task<ActionResult<AdminSellerDto>> ChangeStatusAsync(
        Guid id, SellerStatus target, string? reason, CancellationToken ct, SellerStatus? requireCurrent = null)
    {
        var seller = await _db.Sellers.Include(s => s.User).FirstOrDefaultAsync(s => s.Id == id, ct);
        if (seller == null) return Fail(404, "Магазин не знайдено.");

        if (requireCurrent != null && seller.Status != requireCurrent)
            return Fail(409, "Магазин не заблоковано.", "INVALID_TRANSITION");
        if (seller.IsOfficialPlatform && target != SellerStatus.Approved)
            return Fail(409, "Офіційний магазин платформи не можна відхилити чи заблокувати.", "OFFICIAL_SELLER");

        reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (target is SellerStatus.Rejected or SellerStatus.Blocked && reason == null)
            return Fail(400, "Вкажіть причину.", "REASON_REQUIRED");

        var allowed = target switch
        {
            SellerStatus.Approved => seller.Status != SellerStatus.Approved,
            SellerStatus.Rejected => seller.Status == SellerStatus.Pending,
            SellerStatus.Blocked => seller.Status is SellerStatus.Approved or SellerStatus.Pending,
            _ => false
        };
        if (!allowed)
            return Fail(409, $"Перехід зі статусу {seller.Status} у {target} неможливий.", "INVALID_TRANSITION");

        seller.Status = target;
        seller.StatusReason = target == SellerStatus.Approved ? null : reason;
        seller.StatusChangedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        // товари магазину з'являються/зникають у каталозі
        await ProductCache.BumpAsync(_cache, ct);

        if (seller.User != null)
        {
            await _email.TrySendAsync(_logger, seller.User.Email, $"Магазин {seller.Name} - KYI Marketplace",
                EmailTemplates.SellerStatusChanged(seller.User.FirstName, seller.Name, target, reason, $"{FrontendUrl(_cfg)}/seller"), ct);
        }

        return (await LoadDtoAsync(id, ct))!;
    }

    private async Task<AdminSellerDto?> LoadDtoAsync(Guid id, CancellationToken ct)
    {
        var s = await _db.Sellers.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                Seller = x,
                x.User,
                ProductsCount = x.Products.Count(),
                ActiveProductsCount = x.Products.Count(p => p.IsActive)
            })
            .FirstOrDefaultAsync(ct);
        if (s == null) return null;

        var sales = _db.OrderItems.AsNoTracking()
            .Where(i => i.SellerId == id && i.Order.Status != OrderStatus.Cancelled && i.Order.Status != OrderStatus.Returned);
        var ordersCount = await sales.Select(i => i.OrderId).Distinct().CountAsync(ct);
        var revenue = await sales.SumAsync(i => (decimal?)(i.UnitPriceSnapshot * i.Quantity), ct) ?? 0m;

        var x = s.Seller;
        var u = s.User;
        return new AdminSellerDto(x.Id, x.Name, x.Description, x.LogoUrl, x.Status, x.StatusReason, x.StatusChangedAt,
            x.IsOfficialPlatform, x.Rating, x.UserId, u?.Email, u == null ? null : $"{u.FirstName} {u.LastName}".Trim(),
            u?.PhoneNumber, u?.EmailConfirmed ?? false, u?.IsBlocked ?? false,
            s.ProductsCount, s.ActiveProductsCount, ordersCount, revenue, x.CreatedAt);
    }
}
