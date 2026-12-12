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
        [FromQuery] bool verified = false,
        [FromQuery] int? rating = null,
        CancellationToken ct = default)
    {
        var (p, size) = Paging(page, pageSize, 50);
        var me = CurrentUserId;

        var approved = _db.Reviews.AsNoTracking().Where(r => r.ProductId == productId && r.Status == ModerationStatus.Approved);

        var dist = await approved.GroupBy(r => r.Rating).Select(g => new { Rating = g.Key, Count = g.Count() }).ToListAsync(ct);
        var distribution = Enumerable.Range(1, 5).ToDictionary(i => i, i => dist.FirstOrDefault(d => d.Rating == i)?.Count ?? 0);
        var count = distribution.Values.Sum();
        var average = count == 0 ? 0 : Math.Round(distribution.Sum(kv => kv.Key * kv.Value) / (double)count, 2);
        var percent = distribution.ToDictionary(kv => kv.Key, kv => count == 0 ? 0 : (int)Math.Round(kv.Value * 100.0 / count));
        var withPhotosCount = await approved.CountAsync(r => r.Images.Any(), ct);
        var verifiedCount = await approved.CountAsync(r => r.IsVerifiedPurchase, ct);

        var q = approved;
        if (withPhotos) q = q.Where(r => r.Images.Any());
        if (verified) q = q.Where(r => r.IsVerifiedPurchase);
        if (rating is >= 1 and <= 5) q = q.Where(r => r.Rating == rating);

        var ordered = sort switch
        {
            // "Найкорисніші": за різницею голосів "так" і "ні", далі - новіші
            "helpful" => q.OrderByDescending(r => r.HelpfulCount - r.NotHelpfulCount).ThenByDescending(r => r.HelpfulCount).ThenByDescending(r => r.CreatedAt),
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
                r.VariantName,
                r.HelpfulCount,
                r.NotHelpfulCount,
                MyVote = me == null ? null : r.Votes.Where(v => v.UserId == me).Select(v => (bool?)v.IsHelpful).FirstOrDefault(),
                Images = r.Images.Select(i => i.Url).ToList()
            })
            .ToListAsync(ct);

        var items = rows.Select(r => new ReviewDto(r.Id, r.ProductId, ShortName(r.FirstName, r.LastName), r.AvatarUrl,
            r.Rating, r.Comment, r.Pros, r.Cons, r.IsVerifiedPurchase, r.CreatedAt, r.Images, me != null && r.UserId == me,
            r.VariantName, r.HelpfulCount, r.NotHelpfulCount, r.MyVote)).ToList();

        return new ReviewListDto(new RatingSummaryDto(average, count, distribution, percent, withPhotosCount, verifiedCount),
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

        if (!await _db.Products.AnyAsync(p => p.Id == productId && p.IsActive && p.Seller.Status == SellerStatus.Approved, ct)) return Fail(404, "Товар не знайдено.");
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
            VariantName = await PurchasedVariantNameAsync(uid, productId, ct),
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

    // ---------- "Корисно? Так / Ні" ----------

    /// <summary>Голос за корисність відгуку. Повторний виклик змінює голос; за власний відгук голосувати не можна.</summary>
    [Authorize]
    [HttpPut("reviews/{id:guid}/vote")]
    public async Task<ActionResult<ReviewVoteResultDto>> Vote(Guid id, [FromBody] ReviewVoteRequest r, CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        var review = await _db.Reviews.FirstOrDefaultAsync(x => x.Id == id && x.Status == ModerationStatus.Approved, ct);
        if (review == null) return Fail(404, "Відгук не знайдено.");
        if (review.UserId == uid) return Fail(400, "Не можна голосувати за власний відгук.", "OWN_REVIEW");

        var vote = await _db.ReviewVotes.FirstOrDefaultAsync(v => v.ReviewId == id && v.UserId == uid, ct);
        if (vote == null)
        {
            _db.ReviewVotes.Add(new ReviewVote { ReviewId = id, UserId = uid, IsHelpful = r.IsHelpful });
        }
        else
        {
            vote.IsHelpful = r.IsHelpful;
        }

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Fail(409, "Голос уже враховано. Оновіть сторінку.", "VOTE_CONFLICT");
        }

        return await RecountVotesAsync(review, r.IsHelpful, ct);
    }

    [Authorize]
    [HttpDelete("reviews/{id:guid}/vote")]
    public async Task<ActionResult<ReviewVoteResultDto>> RemoveVote(Guid id, CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        var review = await _db.Reviews.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (review == null) return Fail(404, "Відгук не знайдено.");

        await _db.ReviewVotes.Where(v => v.ReviewId == id && v.UserId == uid).ExecuteDeleteAsync(ct);
        return await RecountVotesAsync(review, null, ct);
    }

    /// <summary>Перерахунок денормалізованих лічильників з таблиці голосів (стійко до паралельних голосів).</summary>
    private async Task<ReviewVoteResultDto> RecountVotesAsync(Review review, bool? myVote, CancellationToken ct)
    {
        var counts = await _db.ReviewVotes.Where(v => v.ReviewId == review.Id)
            .GroupBy(v => v.IsHelpful).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        review.HelpfulCount = counts.FirstOrDefault(c => c.Key)?.Count ?? 0;
        review.NotHelpfulCount = counts.FirstOrDefault(c => !c.Key)?.Count ?? 0;
        await _db.SaveChangesAsync(ct);
        return new ReviewVoteResultDto(review.Id, review.HelpfulCount, review.NotHelpfulCount, myVote);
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

    private async Task<bool> HasPurchasedAsync(Guid userId, Guid productId, CancellationToken ct) =>
        (await DeliveredItemsAsync(userId, productId, ct))?.Any() == true;

    /// <summary>Назва варіанта з останньої доставленої покупки ("Срібний", "256 ГБ") - показується у відгуку.</summary>
    private async Task<string?> PurchasedVariantNameAsync(Guid userId, Guid productId, CancellationToken ct)
    {
        var q = await DeliveredItemsAsync(userId, productId, ct);
        if (q == null) return null;
        var name = await q.OrderByDescending(i => i.Order.CreatedAt)
            .Select(i => i.ProductVariant.VariantNameUk).FirstOrDefaultAsync(ct);
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    private async Task<IQueryable<OrderItem>?> DeliveredItemsAsync(Guid userId, Guid productId, CancellationToken ct)
    {
        var user = await _db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { u.Email, u.EmailConfirmed }).FirstOrDefaultAsync(ct);
        if (user == null) return null;

        var email = user.EmailConfirmed ? user.Email : null;

        // "Придбав" = замовлення доставлене. Також враховуємо замовлення гостя з підтвердженою поштою.
        // IgnoreQueryFilters - щоб покупка не "зникала" після видалення варіанта товару.
        return _db.OrderItems.IgnoreQueryFilters().Where(i =>
            !i.IsDeleted && !i.Order.IsDeleted
            && i.ProductVariant.ProductId == productId
            && i.Order.Status == OrderStatus.Delivered
            && (i.Order.UserId == userId || (email != null && i.Order.CustomerEmail == email)));
    }

    private static string ShortName(string first, string last) =>
        string.IsNullOrWhiteSpace(last) ? first : $"{first} {last[0]}.";

    private static ReviewDto ToDto(Review r, ApplicationUser u, bool mine) =>
        new(r.Id, r.ProductId, ShortName(u.FirstName, u.LastName), u.AvatarUrl, r.Rating, r.Comment, r.Pros, r.Cons,
            r.IsVerifiedPurchase, r.CreatedAt, r.Images.Select(i => i.Url).ToList(), mine,
            r.VariantName, r.HelpfulCount, r.NotHelpfulCount);
}
