namespace KYIMarketplace.Controllers.V1;

[Route("api/v1/brands")]
public class BrandsController : ApiControllerBase
{
    public const string CacheKey = "brands:all:v2";

    private readonly IApplicationDbContext _db;
    private readonly ICacheService _cache;
    private readonly IFileStorageService _storage;

    public BrandsController(IApplicationDbContext db, ICacheService cache, IFileStorageService storage)
    {
        _db = db;
        _cache = cache;
        _storage = storage;
    }

    /// <summary>Усі бренди; featured=true - лише для блоку "Бренди" на головній.</summary>
    [HttpGet]
    public async Task<ActionResult<List<BrandDto>>> GetAll([FromQuery] bool? featured, CancellationToken ct)
    {
        var all = await LoadAllAsync(ct);
        return featured == null ? all : all.Where(b => b.IsFeatured == featured).ToList();
    }

    private async Task<List<BrandDto>> LoadAllAsync(CancellationToken ct)
    {
        var cached = await _cache.GetAsync<List<BrandDto>>(CacheKey, ct);
        if (cached != null) return cached;

        var list = await _db.Brands.AsNoTracking().OrderBy(b => b.Name)
            .Select(b => new BrandDto(b.Id, b.Name, b.Slug, b.LogoUrl, b.IsFeatured)).ToListAsync(ct);
        await _cache.SetAsync(CacheKey, list, TimeSpan.FromMinutes(30), ct);
        return list;
    }

    [Authorize(Roles = "Admin,Seller")]
    [HttpPost]
    public async Task<ActionResult<BrandDto>> Create([FromBody] BrandRequest r, CancellationToken ct)
    {
        var name = r.Name.Trim();
        if (await _db.Brands.AnyAsync(b => b.Name.ToLower() == name.ToLower(), ct))
            return Fail(409, "Бренд з такою назвою вже існує.");

        var slug = await SlugHelper.EnsureUniqueAsync(SlugHelper.Generate(name),
            s => _db.Brands.IgnoreQueryFilters().AnyAsync(b => b.Slug == s, ct));

        var brand = new Brand { Name = name, Slug = slug, LogoUrl = r.LogoUrl, IsFeatured = r.IsFeatured == true && User.IsInRole("Admin") };
        _db.Brands.Add(brand);
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync(CacheKey, ct);
        return StatusCode(StatusCodes.Status201Created, new BrandDto(brand.Id, brand.Name, brand.Slug, brand.LogoUrl, brand.IsFeatured));
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<BrandDto>> Update(Guid id, [FromBody] BrandRequest r, CancellationToken ct)
    {
        var brand = await _db.Brands.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (brand == null) return Fail(404, "Бренд не знайдено.");

        var name = r.Name.Trim();
        if (await _db.Brands.AnyAsync(b => b.Id != id && b.Name.ToLower() == name.ToLower(), ct))
            return Fail(409, "Бренд з такою назвою вже існує.");

        brand.Name = name;
        brand.LogoUrl = r.LogoUrl;
        if (r.IsFeatured != null) brand.IsFeatured = r.IsFeatured.Value;
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync(CacheKey, ct);
        await ProductCache.BumpAsync(_cache, ct);
        return new BrandDto(brand.Id, brand.Name, brand.Slug, brand.LogoUrl, brand.IsFeatured);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("{id:guid}/logo")]
    public async Task<ActionResult<BrandDto>> UploadLogo(Guid id, IFormFile file, CancellationToken ct)
    {
        var error = ImageUploadHelper.Validate(file);
        if (error != null) return Fail(400, error);

        var brand = await _db.Brands.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (brand == null) return Fail(404, "Бренд не знайдено.");

        var old = brand.LogoUrl;
        brand.LogoUrl = await ImageUploadHelper.UploadAsync(_storage, file, "brands", ct);
        await _db.SaveChangesAsync(ct);
        await ImageUploadHelper.TryDeleteAsync(_storage, old, ct);
        await _cache.RemoveAsync(CacheKey, ct);
        return new BrandDto(brand.Id, brand.Name, brand.Slug, brand.LogoUrl, brand.IsFeatured);
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var brand = await _db.Brands.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (brand == null) return Fail(404, "Бренд не знайдено.");
        if (await _db.Products.AnyAsync(p => p.BrandId == id, ct))
            return Fail(409, "Неможливо видалити бренд, до якого прив'язані товари.");

        brand.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync(CacheKey, ct);
        return NoContent();
    }
}
