namespace KYIMarketplace.Controllers.V1;

/// <summary>
/// Кошик. Авторизований - зберігається в PostgreSQL. Гість - в Redis за заголовком X-Cart-Id
/// (якщо заголовка немає, сервер створює id і повертає його в CartDto.CartId та в заголовку відповіді).
/// Після входу фронтенд викликає POST /cart/merge, передаючи X-Cart-Id гостьового кошика.
/// </summary>
[Route("api/v1/cart")]
public class CartController : ApiControllerBase
{
    private const int MaxQtyPerLine = 99;

    private readonly IApplicationDbContext _db;
    private readonly CartStorage _storage;

    public CartController(IApplicationDbContext db, CartStorage storage)
    {
        _db = db;
        _storage = storage;
    }

    private string? HeaderAnonId => CartStorage.ValidateAnonId(Request.Headers[CartStorage.HeaderName].FirstOrDefault());

    private (Guid? UserId, string? AnonId) Identify(bool createIfMissing)
    {
        var uid = CurrentUserId;
        if (uid != null) return (uid, null);

        var anon = HeaderAnonId;
        if (anon == null && createIfMissing) anon = Guid.NewGuid().ToString("N");
        if (anon != null) Response.Headers[CartStorage.HeaderName] = anon;
        return (null, anon);
    }

    [HttpGet]
    public async Task<ActionResult<CartDto>> Get(CancellationToken ct)
    {
        var (uid, anon) = Identify(false);
        var lines = await _storage.LoadAsync(uid, anon, ct);
        return await BuildAsync(uid, anon, lines, ct);
    }

    [HttpPost("items")]
    public async Task<ActionResult<CartDto>> AddItem([FromBody] AddCartItemRequest r, CancellationToken ct)
    {
        var (uid, anon) = Identify(true);

        var stock = await StockOfAsync(r.VariantId, ct);
        if (stock == null) return Fail(404, "Товар не знайдено.");
        if (stock <= 0) return Fail(409, "Товару немає в наявності.", "OUT_OF_STOCK");

        var lines = await _storage.LoadAsync(uid, anon, ct);
        lines.TryGetValue(r.VariantId, out var current);
        lines[r.VariantId] = Math.Min(current + r.Quantity, Math.Min(stock.Value, MaxQtyPerLine));

        await _storage.SaveAsync(uid, anon, lines, ct);
        return await BuildAsync(uid, anon, lines, ct);
    }

    [HttpPut("items/{variantId:guid}")]
    public async Task<ActionResult<CartDto>> UpdateItem(Guid variantId, [FromBody] UpdateCartItemRequest r, CancellationToken ct)
    {
        var (uid, anon) = Identify(true);
        var lines = await _storage.LoadAsync(uid, anon, ct);
        if (!lines.ContainsKey(variantId)) return Fail(404, "Товару немає в кошику.");

        if (r.Quantity == 0)
        {
            lines.Remove(variantId);
        }
        else
        {
            var stock = await StockOfAsync(variantId, ct);
            if (stock == null || stock <= 0) return Fail(409, "Товару немає в наявності.", "OUT_OF_STOCK");
            lines[variantId] = Math.Min(r.Quantity, Math.Min(stock.Value, MaxQtyPerLine));
        }

        await _storage.SaveAsync(uid, anon, lines, ct);
        return await BuildAsync(uid, anon, lines, ct);
    }

    [HttpDelete("items/{variantId:guid}")]
    public async Task<ActionResult<CartDto>> RemoveItem(Guid variantId, CancellationToken ct)
    {
        var (uid, anon) = Identify(false);
        var lines = await _storage.LoadAsync(uid, anon, ct);
        if (lines.Remove(variantId)) await _storage.SaveAsync(uid, anon, lines, ct);
        return await BuildAsync(uid, anon, lines, ct);
    }

    [HttpDelete]
    public async Task<ActionResult<CartDto>> Clear(CancellationToken ct)
    {
        var (uid, anon) = Identify(false);
        await _storage.ClearAsync(uid, anon, ct);
        return new CartDto(anon, new List<CartItemDto>(), 0, 0m, 0m);
    }

    /// <summary>Синхронізація: переносить гостьовий кошик (X-Cart-Id) у кошик користувача.</summary>
    [Authorize]
    [HttpPost("merge")]
    public async Task<ActionResult<CartDto>> Merge(CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        var anon = HeaderAnonId;

        if (anon != null)
        {
            var guest = await _storage.LoadAsync(null, anon, ct);
            if (guest.Count > 0)
            {
                var ids = guest.Keys.ToList();
                var stocks = await _db.ProductVariants.AsNoTracking()
                    .Where(v => ids.Contains(v.Id) && v.Product.IsActive && v.Product.Seller.Status == SellerStatus.Approved)
                    .ToDictionaryAsync(v => v.Id, v => v.StockQuantity, ct);

                var userLines = await _storage.LoadAsync(uid, null, ct);
                foreach (var (variantId, qty) in guest)
                {
                    if (!stocks.TryGetValue(variantId, out var stock) || stock <= 0) continue;
                    userLines.TryGetValue(variantId, out var existing);
                    userLines[variantId] = Math.Min(Math.Min(existing + qty, stock), MaxQtyPerLine);
                }

                await _storage.SaveAsync(uid, null, userLines, ct);
            }

            await _storage.ClearAsync(null, anon, ct);
        }

        var lines = await _storage.LoadAsync(uid, null, ct);
        return await BuildAsync(uid, null, lines, ct);
    }

    // ---------- helpers ----------

    private async Task<int?> StockOfAsync(Guid variantId, CancellationToken ct) =>
        await _db.ProductVariants.AsNoTracking()
            .Where(v => v.Id == variantId && v.Product.IsActive && v.Product.Seller.Status == SellerStatus.Approved)
            .Select(v => (int?)v.StockQuantity)
            .FirstOrDefaultAsync(ct);

    private async Task<CartDto> BuildAsync(Guid? uid, string? anon, Dictionary<Guid, int> lines, CancellationToken ct)
    {
        if (lines.Count == 0) return new CartDto(anon, new List<CartItemDto>(), 0, 0m, 0m);

        var ids = lines.Keys.ToList();
        var rows = await _db.ProductVariants.AsNoTracking()
            .Where(v => ids.Contains(v.Id) && v.Product.IsActive && v.Product.Seller.Status == SellerStatus.Approved)
            .Select(v => new
            {
                v.Id,
                v.ProductId,
                Slug = v.Product.Slug,
                ProductNameUk = v.Product.NameUk,
                ProductNameEn = v.Product.NameEn,
                v.VariantNameUk,
                v.VariantNameEn,
                v.Sku,
                v.Price,
                v.OldPrice,
                v.StockQuantity,
                Image = v.Images.OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault()
            })
            .ToListAsync(ct);

        // прибираємо з кошика позиції, які більше не існують
        if (rows.Count != lines.Count)
        {
            var existing = rows.Select(r => r.Id).ToHashSet();
            foreach (var missing in lines.Keys.Where(k => !existing.Contains(k)).ToList()) lines.Remove(missing);
            await _storage.SaveAsync(uid, anon, lines, ct);
        }

        var items = rows.OrderBy(r => r.ProductNameUk).Select(r =>
        {
            var qty = lines[r.Id];
            return new CartItemDto(r.Id, r.ProductId, r.Slug, r.ProductNameUk, r.ProductNameEn, r.VariantNameUk, r.VariantNameEn,
                r.Sku, r.Image, r.Price, r.OldPrice, qty, r.StockQuantity, r.Price * qty, r.StockQuantity >= qty && qty > 0);
        }).ToList();

        var discount = items.Where(i => i.OldPrice > i.UnitPrice).Sum(i => (i.OldPrice!.Value - i.UnitPrice) * i.Quantity);
        return new CartDto(anon, items, items.Sum(i => i.Quantity), items.Sum(i => i.LineTotal), discount);
    }
}
