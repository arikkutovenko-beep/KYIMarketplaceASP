namespace KYIMarketplace.Common;

/// <summary>
/// Зберігання кошика: авторизований користувач - PostgreSQL (Cart/CartItem), гість - Redis за заголовком X-Cart-Id.
/// Внутрішнє представлення: variantId -> quantity.
/// </summary>
public sealed class CartStorage
{
    public const string HeaderName = "X-Cart-Id";
    private static readonly TimeSpan GuestTtl = TimeSpan.FromDays(30);

    private readonly IApplicationDbContext _db;
    private readonly ICacheService _cache;

    public CartStorage(IApplicationDbContext db, ICacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    private static string Key(string anonId) => $"cart:{anonId}";

    public static string? ValidateAnonId(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        raw = raw.Trim();
        if (raw.Length < 8 || raw.Length > 64) return null;
        return raw.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_') ? raw : null;
    }

    public async Task<Dictionary<Guid, int>> LoadAsync(Guid? userId, string? anonId, CancellationToken ct)
    {
        if (userId != null)
        {
            var uid = userId.Value;
            var items = await _db.CartItems.AsNoTracking()
                .Where(i => i.Cart.UserId == uid)
                .Select(i => new { i.ProductVariantId, i.Quantity })
                .ToListAsync(ct);

            return items.GroupBy(i => i.ProductVariantId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
        }

        if (anonId == null) return new Dictionary<Guid, int>();
        return await _cache.GetAsync<Dictionary<Guid, int>>(Key(anonId), ct) ?? new Dictionary<Guid, int>();
    }

    public async Task SaveAsync(Guid? userId, string? anonId, Dictionary<Guid, int> lines, CancellationToken ct)
    {
        if (userId != null)
        {
            var uid = userId.Value;
            var cart = await _db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.UserId == uid, ct);
            if (cart == null)
            {
                if (lines.Count == 0) return;
                cart = new Cart { UserId = uid };
                _db.Carts.Add(cart);
            }

            var existingIds = cart.Items.Select(i => i.ProductVariantId).ToHashSet();
            foreach (var item in cart.Items.ToList())
            {
                if (lines.TryGetValue(item.ProductVariantId, out var qty)) item.Quantity = qty;
                else _db.CartItems.Remove(item);
            }

            foreach (var line in lines.Where(l => !existingIds.Contains(l.Key)))
            {
                _db.CartItems.Add(new CartItem { CartId = cart.Id, ProductVariantId = line.Key, Quantity = line.Value });
            }

            await _db.SaveChangesAsync(ct);
            return;
        }

        if (anonId == null) return;
        if (lines.Count == 0) await _cache.RemoveAsync(Key(anonId), ct);
        else await _cache.SetAsync(Key(anonId), lines, GuestTtl, ct);
    }

    // ---------- Відкладене "на потім" ----------

    private static string SavedKey(string anonId) => $"cart:saved:{anonId}";

    public async Task<Dictionary<Guid, int>> LoadSavedAsync(Guid? userId, string? anonId, CancellationToken ct)
    {
        if (userId != null)
        {
            var uid = userId.Value;
            return await _db.SavedCartItems.AsNoTracking().Where(i => i.UserId == uid)
                .ToDictionaryAsync(i => i.ProductVariantId, i => i.Quantity, ct);
        }

        if (anonId == null) return new Dictionary<Guid, int>();
        return await _cache.GetAsync<Dictionary<Guid, int>>(SavedKey(anonId), ct) ?? new Dictionary<Guid, int>();
    }

    public async Task SaveSavedAsync(Guid? userId, string? anonId, Dictionary<Guid, int> lines, CancellationToken ct)
    {
        if (userId != null)
        {
            var uid = userId.Value;
            var existing = await _db.SavedCartItems.Where(i => i.UserId == uid).ToListAsync(ct);
            foreach (var item in existing)
            {
                if (lines.TryGetValue(item.ProductVariantId, out var qty)) item.Quantity = qty;
                else _db.SavedCartItems.Remove(item);
            }

            var known = existing.Select(i => i.ProductVariantId).ToHashSet();
            foreach (var line in lines.Where(l => !known.Contains(l.Key)))
                _db.SavedCartItems.Add(new SavedCartItem { UserId = uid, ProductVariantId = line.Key, Quantity = line.Value });

            await _db.SaveChangesAsync(ct);
            return;
        }

        if (anonId == null) return;
        if (lines.Count == 0) await _cache.RemoveAsync(SavedKey(anonId), ct);
        else await _cache.SetAsync(SavedKey(anonId), lines, GuestTtl, ct);
    }

    public Task ClearAsync(Guid? userId, string? anonId, CancellationToken ct) =>
        SaveAsync(userId, anonId, new Dictionary<Guid, int>(), ct);
}
