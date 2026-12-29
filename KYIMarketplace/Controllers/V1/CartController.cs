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
    private readonly IConfiguration _cfg;

    public CartController(IApplicationDbContext db, CartStorage storage, IConfiguration cfg)
    {
        _cfg = cfg;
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
        return await BuildAsync(uid, anon, new Dictionary<Guid, int>(), ct);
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

            var guestSaved = await _storage.LoadSavedAsync(null, anon, ct);
            if (guestSaved.Count > 0)
            {
                var available = await LoadRowsAsync(guestSaved.Keys.ToList(), ct);
                var inCart = await _storage.LoadAsync(uid, null, ct);
                var userSaved = await _storage.LoadSavedAsync(uid, null, ct);
                foreach (var (variantId, qty) in guestSaved)
                {
                    if (available.ContainsKey(variantId) && !inCart.ContainsKey(variantId)) userSaved.TryAdd(variantId, qty);
                }

                await _storage.SaveSavedAsync(uid, null, userSaved, ct);
                await _storage.SaveSavedAsync(null, anon, new Dictionary<Guid, int>(), ct);
            }
        }

        var lines = await _storage.LoadAsync(uid, null, ct);
        return await BuildAsync(uid, null, lines, ct);
    }

    // ---------- Відкласти на потім ----------

    /// <summary>"Save for later": переносить позицію з кошика у відкладені.</summary>
    [HttpPost("items/{variantId:guid}/save-for-later")]
    public async Task<ActionResult<CartDto>> SaveForLater(Guid variantId, CancellationToken ct)
    {
        var (uid, anon) = Identify(false);
        var lines = await _storage.LoadAsync(uid, anon, ct);
        if (!lines.Remove(variantId, out var qty)) return Fail(404, "Товару немає в кошику.");

        // спершу записуємо у відкладені: якщо щось піде не так, товар не загубиться
        var saved = await _storage.LoadSavedAsync(uid, anon, ct);
        saved[variantId] = qty;
        await _storage.SaveSavedAsync(uid, anon, saved, ct);
        await _storage.SaveAsync(uid, anon, lines, ct);
        return await BuildAsync(uid, anon, lines, ct);
    }

    /// <summary>"Move to cart": повертає відкладений товар у кошик.</summary>
    [HttpPost("saved/{variantId:guid}/move-to-cart")]
    public async Task<ActionResult<CartDto>> MoveToCart(Guid variantId, CancellationToken ct)
    {
        var (uid, anon) = Identify(false);
        var saved = await _storage.LoadSavedAsync(uid, anon, ct);
        if (!saved.Remove(variantId, out var qty)) return Fail(404, "Товару немає серед відкладених.");

        var stock = await StockOfAsync(variantId, ct);
        if (stock is null or <= 0) return Fail(409, "Товару немає в наявності.", "OUT_OF_STOCK");

        var lines = await _storage.LoadAsync(uid, anon, ct);
        lines.TryGetValue(variantId, out var current);
        lines[variantId] = Math.Min(current + qty, Math.Min(stock.Value, MaxQtyPerLine));
        await _storage.SaveAsync(uid, anon, lines, ct);
        await _storage.SaveSavedAsync(uid, anon, saved, ct);
        return await BuildAsync(uid, anon, lines, ct);
    }

    [HttpDelete("saved/{variantId:guid}")]
    public async Task<ActionResult<CartDto>> RemoveSaved(Guid variantId, CancellationToken ct)
    {
        var (uid, anon) = Identify(false);
        var saved = await _storage.LoadSavedAsync(uid, anon, ct);
        if (saved.Remove(variantId)) await _storage.SaveSavedAsync(uid, anon, saved, ct);
        return await BuildAsync(uid, anon, await _storage.LoadAsync(uid, anon, ct), ct);
    }

    // ---------- Підсумок і рекомендації ----------

    /// <summary>Блок "Order summary": промокод, доставка, подарункове пакування, економія, поріг безкоштовної доставки.</summary>
    [HttpPost("summary")]
    public async Task<ActionResult<CartSummaryDto>> Summary([FromBody] CartSummaryRequest r, CancellationToken ct)
    {
        if (r.DeliveryMethod != null && !Enum.IsDefined(r.DeliveryMethod.Value)) return Fail(400, "Невідомий спосіб доставки.");

        var (uid, anon) = Identify(false);
        var lines = await _storage.LoadAsync(uid, anon, ct);
        var items = ToItems(lines, await LoadRowsAsync(lines.Keys.ToList(), ct));
        var subTotal = items.Sum(i => i.LineTotal);
        var productDiscount = ProductDiscount(items);
        var wrapPrice = CartPricing.GiftWrapPrice(_cfg);

        string? code = null, promoError = null;
        var promoDiscount = 0m;
        if (!string.IsNullOrWhiteSpace(r.PromoCode) && items.Count > 0)
        {
            code = r.PromoCode.Trim().ToUpperInvariant();
            var promo = await _db.PromoCodes.AsNoTracking().FirstOrDefaultAsync(p => p.Code == code, ct);
            promoError = PromoCodeRules.Validate(promo, subTotal, DateTime.UtcNow);
            if (promoError == null) promoDiscount = PromoCodeRules.Discount(promo!, subTotal);
            else promoError = MessageTranslator.ForRequest(HttpContext, promoError);
        }

        ShippingQuoteDto? quote = null;
        if (items.Count > 0)
        {
            var methods = r.DeliveryMethod != null ? new[] { r.DeliveryMethod.Value } : Enum.GetValues<DeliveryMethod>();
            foreach (var method in methods)
            {
                quote = await ShippingCalculator.QuoteAsync(_db, method, subTotal - promoDiscount, ct);
                if (quote != null) break;
            }

            if (quote == null) return Fail(400, "Цей спосіб доставки тимчасово недоступний.", "DELIVERY_UNAVAILABLE");
        }

        var wrapCost = r.GiftWrap && items.Count > 0 ? wrapPrice : 0m;
        var shipping = quote?.Cost ?? 0m;
        return new CartSummaryDto(items.Sum(i => i.Quantity), subTotal, productDiscount, code, promoDiscount, promoError,
            wrapPrice, wrapCost, quote?.DeliveryMethod, shipping, quote?.FreeFrom, quote?.AmountToFree,
            subTotal - promoDiscount + wrapCost + shipping, productDiscount + promoDiscount);
    }

    /// <summary>"Complete the setup": популярні товари із суміжних категорій, яких ще немає в кошику.</summary>
    [HttpGet("recommendations")]
    public async Task<ActionResult<List<ProductListItemDto>>> RecommendationsForCart(
        [FromServices] ICacheService cache, [FromQuery] int take = 4, CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, 12);
        var (uid, anon) = Identify(false);
        var variantIds = (await _storage.LoadAsync(uid, anon, ct)).Keys.ToList();
        var inCart = await _db.ProductVariants.AsNoTracking().Where(v => variantIds.Contains(v.Id))
            .Select(v => new { v.ProductId, v.Product.CategoryId }).ToListAsync(ct);

        // суміжні категорії: той самий розділ, але не сама категорія товару (до навушників - чохол, а не ще одні навушники)
        var all = await CategoryTreeHelper.GetAllAsync(_db, cache, ct);
        var own = inCart.Select(x => x.CategoryId).Distinct().ToList();
        var related = own.Select(id => CategoryTreeHelper.Chain(all, id).FirstOrDefault()).Where(root => root != null)
            .SelectMany(root => CategoryTreeHelper.DescendantIds(all, root!.Id)).Distinct().Except(own).ToList();

        return await Recommendations.BuildAsync(_db, related, inCart.Select(x => x.ProductId).Distinct().ToList(), take, ct);
    }

    // ---------- helpers ----------

    private async Task<int?> StockOfAsync(Guid variantId, CancellationToken ct) =>
        await _db.ProductVariants.AsNoTracking()
            .Where(v => v.Id == variantId && v.Product.IsActive && v.Product.Seller.Status == SellerStatus.Approved)
            .Select(v => (int?)v.StockQuantity)
            .FirstOrDefaultAsync(ct);

    /// <summary>Доступні покупцям варіанти: variantId -> дані для рядка кошика.</summary>
    private async Task<Dictionary<Guid, CartRow>> LoadRowsAsync(List<Guid> ids, CancellationToken ct) =>
        (await _db.ProductVariants.AsNoTracking()
            .Where(v => ids.Contains(v.Id) && v.Product.IsActive && v.Product.Seller.Status == SellerStatus.Approved)
            .Select(v => new CartRow(v.Id, v.ProductId, v.Product.Slug, v.Product.NameUk, v.Product.NameEn, v.VariantNameUk, v.VariantNameEn,
                v.Sku, v.Price, v.OldPrice, v.StockQuantity,
                v.Images.OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(),
                v.Product.Brand.Name, v.Product.ShortDescriptionUk, v.Product.ShortDescriptionEn))
            .ToListAsync(ct)).ToDictionary(r => r.Id);

    private sealed record CartRow(Guid Id, Guid ProductId, string Slug, string NameUk, string NameEn, string VariantNameUk, string VariantNameEn,
        string Sku, decimal Price, decimal? OldPrice, int Stock, string? Image, string Brand, string? ShortUk, string? ShortEn);

    private static List<CartItemDto> ToItems(Dictionary<Guid, int> lines, Dictionary<Guid, CartRow> rows) =>
        lines.Where(l => rows.ContainsKey(l.Key))
            .Select(l => (Row: rows[l.Key], Qty: l.Value))
            .OrderBy(x => x.Row.NameUk).ThenBy(x => x.Row.Id)
            .Select(x => new CartItemDto(x.Row.Id, x.Row.ProductId, x.Row.Slug, x.Row.NameUk, x.Row.NameEn, x.Row.VariantNameUk, x.Row.VariantNameEn,
                x.Row.Sku, x.Row.Image, x.Row.Price, x.Row.OldPrice, x.Qty, x.Row.Stock, x.Row.Price * x.Qty, x.Row.Stock >= x.Qty && x.Qty > 0,
                x.Row.Brand, x.Row.ShortUk, x.Row.ShortEn, ColorPalette.HexOf(x.Row.VariantNameEn)))
            .ToList();

    private async Task<CartDto> BuildAsync(Guid? uid, string? anon, Dictionary<Guid, int> lines, CancellationToken ct)
    {
        var saved = await _storage.LoadSavedAsync(uid, anon, ct);
        if (lines.Count == 0 && saved.Count == 0) return new CartDto(anon, new List<CartItemDto>(), 0, 0m, 0m, new List<CartItemDto>());

        var rows = await LoadRowsAsync(lines.Keys.Union(saved.Keys).ToList(), ct);

        // прибираємо позиції, які більше не існують
        if (RemoveMissing(lines, rows)) await _storage.SaveAsync(uid, anon, lines, ct);
        if (RemoveMissing(saved, rows)) await _storage.SaveSavedAsync(uid, anon, saved, ct);

        var items = ToItems(lines, rows);
        return new CartDto(anon, items, items.Sum(i => i.Quantity), items.Sum(i => i.LineTotal), ProductDiscount(items), ToItems(saved, rows));
    }

    private static decimal ProductDiscount(IEnumerable<CartItemDto> items) =>
        items.Where(i => i.OldPrice > i.UnitPrice).Sum(i => (i.OldPrice!.Value - i.UnitPrice) * i.Quantity);

    private static bool RemoveMissing(Dictionary<Guid, int> lines, Dictionary<Guid, CartRow> rows)
    {
        var missing = lines.Keys.Where(k => !rows.ContainsKey(k)).ToList();
        foreach (var id in missing) lines.Remove(id);
        return missing.Count > 0;
    }
}
