namespace KYIMarketplace.Controllers.V1;

[Route("api/v1")]
public class ReviewsController : ApiControllerBase
{
    private const int MaxImages = 5;

    private readonly IApplicationDbContext _db;
    private readonly IFileStorageService _storage;
    private readonly ICacheService _cache;
    private readonly IConfiguration _cfg;

    public ReviewsController(IApplicationDbContext db, IFileStorageService storage, ICacheService cache, IConfiguration cfg)
    {
        _db = db;
        _storage = storage;
        _cache = cache;
        _cfg = cfg;
    }

    private bool RequireApproval => _cfg.GetValue("Moderation:RequireApproval", false);

    // ---------- Перегляд ----------

    [HttpGet("products/{productId:guid}/reviews")]
    public async Task<ActionResult<ReviewListDto>> List(
        Guid productId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? sort = null,
        [FromQuery] bool withPhotos = false,
        CancellationToken ct = default)
    {
        var (p, size) = Paging(page, pageSize, 50);
        var me = CurrentUserId;

        var approved = _db.Reviews.AsNoTracking().Where(r => r.ProductId == productId && r.Status == ModerationStatus.Approved);

        var dist = await approved.GroupBy(r => r.Rating).Select(g => new { Rating = g.Key, Count = g.Count() }).ToListAsync(ct);
        var distribution = Enumerable.Range(1, 5).ToDictionary(i => i, i => dist.FirstOrDefault(d => d.Rating == i)?.Count ?? 0);
        var count = distribution.Values.Sum();
        var average = count == 0 ? 0 : Math.Round(distribution.Sum(kv => kv.Key * kv.Value) / (double)count, 2);

        var q = approved;
        if (withPhotos) q = q.Where(r => r.Images.Any());

        var ordered = sort switch
        {
            "rating_high" => q.OrderByDescending(r => r.Rating).ThenByDescending(r => r.CreatedAt),
            "rating_low" => q.OrderBy(r => r.Rating).ThenByDescending(r => r.CreatedAt),
            _ => q.OrderByDescending(r => r.CreatedAt)
        };

        var total = await q.CountAsync(ct);
        var rows = await ordered.Skip((p - 1) * size).Take(size)
            .Select(r => new
            {
                r.Id,
                r.ProductId,
                r.UserId,
                r.User.FirstName,
                r.User.LastName,
                r.User.AvatarUrl,
                r.Rating,
                r.Comment,
                r.Pros,
                r.Cons,
                r.IsVerifiedPurchase,
                r.CreatedAt,
                Images = r.Images.Select(i => i.Url).ToList()
            })
            .ToListAsync(ct);

        var items = rows.Select(r => new ReviewDto(r.Id, r.ProductId, ShortName(r.FirstName, r.LastName), r.AvatarUrl,
            r.Rating, r.Comment, r.Pros, r.Cons, r.IsVerifiedPurchase, r.CreatedAt, r.Images, me != null && r.UserId == me)).ToList();

        return new ReviewListDto(new RatingSummaryDto(average, count, distribution),
            new PaginatedList<ReviewDto>(items, total, p, size));
    }

    /// <summary>Чи може поточний користувач залишити відгук (купував товар, ще не залишав).</summary>
    [Authorize]
    [HttpGet("products/{productId:guid}/reviews/eligibility")]
    public async Task<ActionResult<ReviewEligibilityDto>> Eligibility(Guid productId, CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        var purchased = await HasPurchasedAsync(uid, productId, ct);
        var already = await _db.Reviews.AnyAsync(r => r.ProductId == productId && r.UserId == uid, ct);
        return new ReviewEligibilityDto(purchased && !already, already, purchased);
    }

    // ---------- Створення / редагування ----------

    [Authorize]
    [HttpPost("products/{productId:guid}/reviews")]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<ReviewDto>> Create(Guid productId, [FromForm] CreateReviewForm form, CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == uid, ct);
        if (user == null || user.IsBlocked) return Fail(403, "Ви не можете залишати відгуки.", "USER_BLOCKED");

        if (!await _db.Products.AnyAsync(p => p.Id == productId && p.IsActive, ct)) return Fail(404, "Товар не знайдено.");
        if (!await HasPurchasedAsync(uid, productId, ct))
            return Fail(403, "Залишити відгук можуть лише покупці, які отримали цей товар.", "NOT_PURCHASED");
        if (await _db.Reviews.AnyAsync(r => r.ProductId == productId && r.UserId == uid, ct))
            return Fail(409, "Ви вже залишали відгук на цей товар.", "ALREADY_REVIEWED");

        var files = form.Images ?? new List<IFormFile>();
        if (files.Count > MaxImages) return Fail(400, $"Максимум {MaxImages} фото.");
        foreach (var f in files)
        {
            var error = ImageUploadHelper.Validate(f);
            if (error != null) return Fail(400, error);
        }

        var review = new Review
        {
            ProductId = productId,
            UserId = uid,
            Rating = form.Rating,
            Comment = form.Comment.Trim(),
            Pros = form.Pros?.Trim(),
            Cons = form.Cons?.Trim(),
            IsVerifiedPurchase = true,
            Status = RequireApproval ? ModerationStatus.Pending : ModerationStatus.Approved
        };

        foreach (var f in files)
        {
            review.Images.Add(new ReviewImage { Url = await ImageUploadHelper.UploadAsync(_storage, f, $"reviews/{productId}", ct) });
        }

        _db.Reviews.Add(review);
        await _db.SaveChangesAsync(ct);

        if (review.Status == ModerationStatus.Approved)
        {
            await RatingHelper.RecalculateAsync(_db, productId, ct);
            await ProductCache.BumpAsync(_cache, ct);
        }

        return StatusCode(StatusCodes.Status201Created, ToDto(review, user, true));
    }

    [Authorize]
    [HttpPut("reviews/{id:guid}")]
    public async Task<ActionResult<ReviewDto>> Update(Guid id, [FromBody] UpdateReviewRequest r, CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        var review = await _db.Reviews.Include(x => x.Images).Include(x => x.User)
            .FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid, ct);
        if (review == null) return Fail(404, "Відгук не знайдено.");
        if (review.User.IsBlocked) return Fail(403, "Ви не можете редагувати відгуки.", "USER_BLOCKED");

        review.Rating = r.Rating;
        review.Comment = r.Comment.Trim();
        review.Pros = r.Pros?.Trim();
        review.Cons = r.Cons?.Trim();
        review.Status = RequireApproval ? ModerationStatus.Pending : ModerationStatus.Approved;
        await _db.SaveChangesAsync(ct);

        await RatingHelper.RecalculateAsync(_db, review.ProductId, ct);
        await ProductCache.BumpAsync(_cache, ct);
        return ToDto(review, review.User, true);
    }

    [Authorize]
    [HttpDelete("reviews/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        var review = await _db.Reviews.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid, ct);
        if (review == null) return Fail(404, "Відгук не знайдено.");

        review.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await RatingHelper.RecalculateAsync(_db, review.ProductId, ct);
        await ProductCache.BumpAsync(_cache, ct);
        return NoContent();
    }

    // ---------- Скарга ----------

    [Authorize]
    [HttpPost("reviews/{id:guid}/complaints")]
    public async Task<IActionResult> Complain(Guid id, [FromBody] ComplaintRequest r, CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        var review = await _db.Reviews.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Status == ModerationStatus.Approved, ct);
        if (review == null) return Fail(404, "Відгук не знайдено.");
        if (review.UserId == uid) return Fail(400, "Не можна скаржитись на власний відгук.");

        if (await _db.Complaints.AnyAsync(c => c.ReviewId == id && c.UserId == uid && c.Status == ModerationStatus.Pending, ct))
            return Fail(409, "Ви вже надіслали скаргу на цей відгук.");

        _db.Complaints.Add(new Complaint { UserId = uid, ReviewId = id, Reason = r.Reason.Trim() });
        await _db.SaveChangesAsync(ct);
        return StatusCode(StatusCodes.Status201Created, new MessageResponse("Скаргу надіслано на модерацію."));
    }

    // ---------- helpers ----------

    private async Task<bool> HasPurchasedAsync(Guid userId, Guid productId, CancellationToken ct)
    {
        var user = await _db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { u.Email, u.EmailConfirmed }).FirstOrDefaultAsync(ct);
        if (user == null) return false;

        var email = user.EmailConfirmed ? user.Email : null;

        // "Придбав" = замовлення доставлене. Також враховуємо замовлення гостя з підтвердженою поштою.
        // IgnoreQueryFilters - щоб покупка не "зникала" після видалення варіанта товару.
        return await _db.OrderItems.IgnoreQueryFilters().AnyAsync(i =>
            !i.IsDeleted && !i.Order.IsDeleted
            && i.ProductVariant.ProductId == productId
            && i.Order.Status == OrderStatus.Delivered
            && (i.Order.UserId == userId || (email != null && i.Order.CustomerEmail == email)), ct);
    }

    private static string ShortName(string first, string last) =>
        string.IsNullOrWhiteSpace(last) ? first : $"{first} {last[0]}.";

    private static ReviewDto ToDto(Review r, ApplicationUser u, bool mine) =>
        new(r.Id, r.ProductId, ShortName(u.FirstName, u.LastName), u.AvatarUrl, r.Rating, r.Comment, r.Pros, r.Cons,
            r.IsVerifiedPurchase, r.CreatedAt, r.Images.Select(i => i.Url).ToList(), mine);
}
