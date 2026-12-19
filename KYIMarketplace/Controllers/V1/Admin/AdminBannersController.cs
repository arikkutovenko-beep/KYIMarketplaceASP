namespace KYIMarketplace.Controllers.V1.Admin;

[Authorize(Roles = "Admin")]
[Route("api/v1/admin/banners")]
public class AdminBannersController : ApiControllerBase
{
    private readonly IApplicationDbContext _db;
    private readonly IFileStorageService _storage;
    private readonly ICacheService _cache;

    public AdminBannersController(IApplicationDbContext db, IFileStorageService storage, ICacheService cache)
    {
        _db = db;
        _storage = storage;
        _cache = cache;
    }

    private static BannerDto ToDto(Banner b) => BannerMapper.ToDto(b);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void ApplyTexts(Banner banner, BannerForm form)
    {
        banner.Placement = form.Placement;
        banner.SubtitleUk = Clean(form.SubtitleUk);
        banner.SubtitleEn = Clean(form.SubtitleEn) ?? banner.SubtitleUk;
        banner.ButtonTextUk = Clean(form.ButtonTextUk);
        banner.ButtonTextEn = Clean(form.ButtonTextEn) ?? banner.ButtonTextUk;
    }

    [HttpGet]
    public async Task<ActionResult<List<BannerDto>>> GetAll(CancellationToken ct) =>
        await _db.Banners.AsNoTracking().OrderBy(b => b.Placement).ThenBy(b => b.SortOrder)
            .Select(BannerMapper.Projection)
            .ToListAsync(ct);

    [HttpPost]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<BannerDto>> Create([FromForm] BannerForm form, CancellationToken ct)
    {
        if (!Enum.IsDefined(form.Placement)) return Fail(400, "Невідоме місце банера.");
        if (form.Image == null) return Fail(400, "Додайте зображення банера.");
        var error = ImageUploadHelper.Validate(form.Image);
        if (error != null) return Fail(400, error);

        var banner = new Banner
        {
            TitleUk = form.TitleUk.Trim(),
            TitleEn = string.IsNullOrWhiteSpace(form.TitleEn) ? form.TitleUk.Trim() : form.TitleEn.Trim(),
            TargetUrl = form.TargetUrl.Trim(),
            SortOrder = form.SortOrder,
            IsActive = form.IsActive,
            ImageUrl = await ImageUploadHelper.UploadAsync(_storage, form.Image, "banners", ct)
        };

        ApplyTexts(banner, form);
        _db.Banners.Add(banner);
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync(BannersController.CacheKey, ct);
        return StatusCode(StatusCodes.Status201Created, ToDto(banner));
    }

    [HttpPut("{id:guid}")]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<BannerDto>> Update(Guid id, [FromForm] BannerForm form, CancellationToken ct)
    {
        var banner = await _db.Banners.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (banner == null) return Fail(404, "Банер не знайдено.");

        if (!Enum.IsDefined(form.Placement)) return Fail(400, "Невідоме місце банера.");

        string? oldImage = null;
        if (form.Image != null)
        {
            var error = ImageUploadHelper.Validate(form.Image);
            if (error != null) return Fail(400, error);
            oldImage = banner.ImageUrl;
            banner.ImageUrl = await ImageUploadHelper.UploadAsync(_storage, form.Image, "banners", ct);
        }

        banner.TitleUk = form.TitleUk.Trim();
        banner.TitleEn = string.IsNullOrWhiteSpace(form.TitleEn) ? banner.TitleUk : form.TitleEn.Trim();
        banner.TargetUrl = form.TargetUrl.Trim();
        banner.SortOrder = form.SortOrder;
        banner.IsActive = form.IsActive;
        ApplyTexts(banner, form);

        await _db.SaveChangesAsync(ct);
        await ImageUploadHelper.TryDeleteAsync(_storage, oldImage, ct);
        await _cache.RemoveAsync(BannersController.CacheKey, ct);
        return ToDto(banner);
    }

    [HttpPatch("{id:guid}/active")]
    public async Task<IActionResult> SetActive(Guid id, [FromBody] SetActiveRequest r, CancellationToken ct)
    {
        var banner = await _db.Banners.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (banner == null) return Fail(404, "Банер не знайдено.");

        banner.IsActive = r.IsActive;
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync(BannersController.CacheKey, ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var banner = await _db.Banners.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (banner == null) return Fail(404, "Банер не знайдено.");

        banner.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await ImageUploadHelper.TryDeleteAsync(_storage, banner.ImageUrl, ct);
        await _cache.RemoveAsync(BannersController.CacheKey, ct);
        return NoContent();
    }
}
