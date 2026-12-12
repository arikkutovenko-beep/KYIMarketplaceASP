namespace KYIMarketplace.Controllers.V1;

/// <summary>
/// Публічна сторінка магазину. Товари магазину - через GET /api/v1/products?sellerIds={id}
/// (з усіма фільтрами, сортуванням і пагінацією каталогу).
/// </summary>
[Route("api/v1/sellers")]
public class SellersController : ApiControllerBase
{
    private readonly IApplicationDbContext _db;

    public SellersController(IApplicationDbContext db)
    {
        _db = db;
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PublicSellerDto>> Get(Guid id, CancellationToken ct)
    {
        var seller = await _db.Sellers.AsNoTracking()
            .Where(s => s.Id == id && s.Status == SellerStatus.Approved)
            .Select(s => new PublicSellerDto(
                s.Id, s.Name, s.Description, s.LogoUrl, s.Rating,
                s.Products.Where(p => p.IsActive).Sum(p => p.ReviewsCount),
                s.Products.Count(p => p.IsActive),
                s.IsOfficialPlatform,
                s.CreatedAt))
            .FirstOrDefaultAsync(ct);

        return seller == null ? Fail(404, "Магазин не знайдено.") : seller;
    }
}
