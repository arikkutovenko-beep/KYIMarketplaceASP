namespace KYIMarketplace.Controllers.V1.Admin;

[Authorize(Roles = "Admin")]
[Route("api/v1/admin/products")]
public class AdminProductsController : ProductManagementControllerBase
{
    public AdminProductsController(IApplicationDbContext db, IFileStorageService storage, ICacheService cache)
        : base(db, storage, cache)
    {
    }

    protected override bool IsAdminScope => true;

    protected override Task<Guid?> ResolveSellerScopeAsync(CancellationToken ct) => Task.FromResult<Guid?>(null);

    // ---------- Акції та знижки ----------

    /// <summary>Масова знижка: Price зменшується на відсоток, початкова ціна зберігається в OldPrice.</summary>
    [HttpPost("discounts/apply")]
    public async Task<ActionResult<MessageResponse>> ApplyDiscount([FromBody] ApplyDiscountRequest r, CancellationToken ct)
    {
        var variants = await FilterVariantsAsync(r.CategoryId, r.ProductIds, r.SellerId, r.BrandId, ct);
        if (variants == null) return Fail(400, "Вкажіть хоча б один критерій: categoryId, productIds, sellerId або brandId.");

        foreach (var v in variants)
        {
            var basePrice = v.OldPrice ?? v.Price;
            v.OldPrice = basePrice;
            v.Price = Math.Max(0.01m, Math.Round(basePrice * (100 - r.Percent) / 100m, 2));
        }

        await Db.SaveChangesAsync(ct);
        await ProductCache.BumpAsync(Cache, ct);
        return new MessageResponse($"Знижку застосовано до {variants.Count} варіантів.");
    }

    /// <summary>Скасування знижок: Price повертається до OldPrice.</summary>
    [HttpPost("discounts/clear")]
    public async Task<ActionResult<MessageResponse>> ClearDiscount([FromBody] ClearDiscountRequest r, CancellationToken ct)
    {
        var variants = await FilterVariantsAsync(r.CategoryId, r.ProductIds, r.SellerId, r.BrandId, ct);
        if (variants == null) return Fail(400, "Вкажіть хоча б один критерій: categoryId, productIds, sellerId або brandId.");

        var restored = 0;
        foreach (var v in variants.Where(x => x.OldPrice != null))
        {
            v.Price = v.OldPrice!.Value;
            v.OldPrice = null;
            restored++;
        }

        await Db.SaveChangesAsync(ct);
        await ProductCache.BumpAsync(Cache, ct);
        return new MessageResponse($"Знижки скасовано для {restored} варіантів.");
    }

    private async Task<List<ProductVariant>?> FilterVariantsAsync(
        Guid? categoryId, List<Guid>? productIds, Guid? sellerId, Guid? brandId, CancellationToken ct)
    {
        if (categoryId == null && productIds is not { Count: > 0 } && sellerId == null && brandId == null) return null;

        var q = Db.ProductVariants.AsQueryable();

        if (categoryId != null)
        {
            var all = await CategoryTreeHelper.GetAllAsync(Db, Cache, ct);
            var ids = CategoryTreeHelper.DescendantIds(all, categoryId.Value);
            q = q.Where(v => ids.Contains(v.Product.CategoryId));
        }

        if (productIds is { Count: > 0 }) q = q.Where(v => productIds.Contains(v.ProductId));
        if (sellerId != null) q = q.Where(v => v.Product.SellerId == sellerId);
        if (brandId != null) q = q.Where(v => v.Product.BrandId == brandId);

        return await q.ToListAsync(ct);
    }
}
