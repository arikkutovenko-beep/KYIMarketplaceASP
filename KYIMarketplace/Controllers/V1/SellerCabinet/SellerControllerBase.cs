namespace KYIMarketplace.Controllers.V1.SellerCabinet;

/// <summary>Базовий контролер кабінету продавця: визначає магазин поточного користувача.</summary>
[Authorize(Roles = "Seller")]
public abstract class SellerControllerBase : ApiControllerBase
{
    protected readonly IApplicationDbContext Db;

    protected SellerControllerBase(IApplicationDbContext db)
    {
        Db = db;
    }

    protected async Task<Guid?> CurrentSellerIdAsync(CancellationToken ct)
    {
        var uid = CurrentUserId;
        return await Db.Sellers.AsNoTracking()
            .Where(s => s.UserId == uid)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(ct);
    }

    protected ObjectResult SellerNotFound() => Fail(403, "Профіль продавця не знайдено.", "SELLER_NOT_FOUND");
}
