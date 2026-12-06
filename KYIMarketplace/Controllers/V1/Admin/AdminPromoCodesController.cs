namespace KYIMarketplace.Controllers.V1.Admin;

[Authorize(Roles = "Admin")]
[Route("api/v1/admin/promo-codes")]
public class AdminPromoCodesController : ApiControllerBase
{
    private readonly IApplicationDbContext _db;

    public AdminPromoCodesController(IApplicationDbContext db)
    {
        _db = db;
    }

    private static PromoCodeDto ToDto(PromoCode p) =>
        new(p.Id, p.Code, p.DiscountPercent, p.MaxDiscountAmount, p.MinOrderAmount, p.ValidFrom, p.ValidTo, p.UsageLimit, p.UsedCount, p.IsActive);

    [HttpGet]
    public async Task<ActionResult<PaginatedList<PromoCodeDto>>> List(
        [FromQuery] string? search, [FromQuery] bool? isActive, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var (p, size) = Paging(page, pageSize);
        var q = _db.PromoCodes.AsNoTracking().AsQueryable();
        if (isActive != null) q = q.Where(x => x.IsActive == isActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{SearchHelper.EscapeLike(search.Trim())}%";
            q = q.Where(x => EF.Functions.ILike(x.Code, pattern));
        }

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(x => x.CreatedAt).Skip((p - 1) * size).Take(size).ToListAsync(ct);
        return new PaginatedList<PromoCodeDto>(rows.Select(ToDto).ToList(), total, p, size);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PromoCodeDto>> Get(Guid id, CancellationToken ct)
    {
        var promo = await _db.PromoCodes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (promo == null) return Fail(404, "Промокод не знайдено.");
        return ToDto(promo);
    }

    [HttpPost]
    public async Task<ActionResult<PromoCodeDto>> Create([FromBody] PromoCodeRequest r, CancellationToken ct)
    {
        var error = Validate(r);
        if (error != null) return error;

        var code = r.Code.Trim().ToUpperInvariant();
        if (await _db.PromoCodes.IgnoreQueryFilters().AnyAsync(x => x.Code == code, ct))
            return Fail(409, "Промокод з таким кодом вже існує.", "CODE_TAKEN");

        var promo = new PromoCode();
        Apply(promo, r, code);
        _db.PromoCodes.Add(promo);
        await _db.SaveChangesAsync(ct);
        return StatusCode(StatusCodes.Status201Created, ToDto(promo));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<PromoCodeDto>> Update(Guid id, [FromBody] PromoCodeRequest r, CancellationToken ct)
    {
        var error = Validate(r);
        if (error != null) return error;

        var promo = await _db.PromoCodes.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (promo == null) return Fail(404, "Промокод не знайдено.");

        var code = r.Code.Trim().ToUpperInvariant();
        if (await _db.PromoCodes.IgnoreQueryFilters().AnyAsync(x => x.Code == code && x.Id != id, ct))
            return Fail(409, "Промокод з таким кодом вже існує.", "CODE_TAKEN");

        Apply(promo, r, code);
        await _db.SaveChangesAsync(ct);
        return ToDto(promo);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var promo = await _db.PromoCodes.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (promo == null) return Fail(404, "Промокод не знайдено.");

        promo.IsDeleted = true; // використані в замовленнях промокоди лишаються в історії
        promo.IsActive = false;
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    private ObjectResult? Validate(PromoCodeRequest r)
    {
        if (r.ValidTo <= r.ValidFrom) return Fail(400, "Дата завершення має бути пізнішою за дату початку.");
        if (r.MaxDiscountAmount != null && r.MaxDiscountAmount <= 0) return Fail(400, "Максимальна знижка має бути більшою за 0.");
        if (r.UsageLimit != null && r.UsageLimit <= 0) return Fail(400, "Ліміт використань має бути більшим за 0.");
        return null;
    }

    private static void Apply(PromoCode p, PromoCodeRequest r, string code)
    {
        p.Code = code;
        p.DiscountPercent = r.DiscountPercent;
        p.MaxDiscountAmount = r.MaxDiscountAmount;
        p.MinOrderAmount = r.MinOrderAmount;
        p.ValidFrom = DateHelper.AsUtc(r.ValidFrom);
        p.ValidTo = DateHelper.AsUtc(r.ValidTo);
        p.UsageLimit = r.UsageLimit;
        p.IsActive = r.IsActive;
    }
}
