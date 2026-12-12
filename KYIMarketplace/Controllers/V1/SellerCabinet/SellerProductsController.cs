namespace KYIMarketplace.Controllers.V1.SellerCabinet;

/// <summary>Кабінет продавця: список та керування власними товарами.</summary>
[Authorize(Roles = "Seller")]
[RequireApprovedSeller]
[Route("api/v1/seller/products")]
public class SellerProductsController : ProductManagementControllerBase
{
    public SellerProductsController(IApplicationDbContext db, IFileStorageService storage, ICacheService cache)
        : base(db, storage, cache)
    {
    }

    protected override bool IsAdminScope => false;

    protected override async Task<Guid?> ResolveSellerScopeAsync(CancellationToken ct)
    {
        var uid = CurrentUserId;
        return await Db.Sellers.AsNoTracking()
            .Where(s => s.UserId == uid)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(ct);
    }
}
