namespace KYIMarketplace.Controllers.V1.Admin;

/// <summary>Модерація відгуків, питань та скарг.</summary>
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/moderation")]
public class AdminModerationController : ApiControllerBase
{
    private readonly IApplicationDbContext _db;
    private readonly ICacheService _cache;

    public AdminModerationController(IApplicationDbContext db, ICacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    // ---------- Відгуки ----------

    [HttpGet("reviews")]
    public async Task<ActionResult<PaginatedList<AdminReviewDto>>> Reviews([FromQuery] ModerationQuery f, CancellationToken ct)
    {
        var (page, size) = Paging(f.Page, f.PageSize);
        var q = _db.Reviews.AsNoTracking().AsQueryable();
        if (f.Status != null) q = q.Where(r => r.Status == f.Status);

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(r => r.CreatedAt).Skip((page - 1) * size).Take(size)
            .Select(r => new
            {
                r.Id, r.ProductId, ProductName = r.Product.NameUk, r.UserId, r.User.FirstName, r.User.LastName,
                r.Rating, r.Comment, r.Pros, r.Cons, r.Status, r.CreatedAt,
                Images = r.Images.Select(i => i.Url).ToList(),
                Pending = _db.Complaints.Count(c => c.ReviewId == r.Id && c.Status == ModerationStatus.Pending)
            })
            .ToListAsync(ct);

        var items = rows.Select(r => new AdminReviewDto(r.Id, r.ProductId, r.ProductName, r.UserId,
            $"{r.FirstName} {r.LastName}".Trim(), r.Rating, r.Comment, r.Pros, r.Cons, r.Status, r.CreatedAt, r.Images, r.Pending)).ToList();

        return new PaginatedList<AdminReviewDto>(items, total, page, size);
    }

    [HttpPut("reviews/{id:guid}/status")]
    public async Task<IActionResult> SetReviewStatus(Guid id, [FromBody] SetModerationStatusRequest r, CancellationToken ct)
    {
        var review = await _db.Reviews.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (review == null) return Fail(404, "Відгук не знайдено.");

        review.Status = r.Status;
        await _db.SaveChangesAsync(ct);
        await RatingHelper.RecalculateAsync(_db, review.ProductId, ct);
        await ProductCache.BumpAsync(_cache, ct);
        return NoContent();
    }

    [HttpDelete("reviews/{id:guid}")]
    public async Task<IActionResult> DeleteReview(Guid id, [FromQuery] bool blockAuthor, CancellationToken ct)
    {
        var review = await _db.Reviews.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (review == null) return Fail(404, "Відгук не знайдено.");

        await RemoveReviewAsync(review, ct);
        if (blockAuthor) await UserModeration.BlockAsync(_db, review.UserId, ct);
        return NoContent();
    }

    // ---------- Питання / відповіді ----------

    [HttpGet("questions")]
    public async Task<ActionResult<PaginatedList<AdminQuestionDto>>> Questions([FromQuery] ModerationQuery f, CancellationToken ct)
    {
        var (page, size) = Paging(f.Page, f.PageSize);
        var q = _db.ProductQuestions.AsNoTracking().AsQueryable();
        if (f.Status != null) q = q.Where(x => x.Status == f.Status);

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(x => x.CreatedAt).Skip((page - 1) * size).Take(size)
            .Select(x => new
            {
                x.Id, x.ProductId, ProductName = x.Product.NameUk, x.UserId, x.User.FirstName, x.User.LastName,
                x.QuestionText, x.Status, x.CreatedAt, AnswersCount = x.Answers.Count
            })
            .ToListAsync(ct);

        var items = rows.Select(x => new AdminQuestionDto(x.Id, x.ProductId, x.ProductName, x.UserId,
            $"{x.FirstName} {x.LastName}".Trim(), x.QuestionText, x.Status, x.CreatedAt, x.AnswersCount)).ToList();

        return new PaginatedList<AdminQuestionDto>(items, total, page, size);
    }

    [HttpPut("questions/{id:guid}/status")]
    public async Task<IActionResult> SetQuestionStatus(Guid id, [FromBody] SetModerationStatusRequest r, CancellationToken ct)
    {
        var question = await _db.ProductQuestions.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (question == null) return Fail(404, "Питання не знайдено.");

        question.Status = r.Status;
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("questions/{id:guid}")]
    public async Task<IActionResult> DeleteQuestion(Guid id, [FromQuery] bool blockAuthor, CancellationToken ct)
    {
        var question = await _db.ProductQuestions.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (question == null) return Fail(404, "Питання не знайдено.");

        question.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        if (blockAuthor) await UserModeration.BlockAsync(_db, question.UserId, ct);
        return NoContent();
    }

    [HttpDelete("answers/{id:guid}")]
    public async Task<IActionResult> DeleteAnswer(Guid id, [FromQuery] bool blockAuthor, CancellationToken ct)
    {
        var answer = await _db.QuestionAnswers.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (answer == null) return Fail(404, "Відповідь не знайдено.");

        answer.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        if (blockAuthor) await UserModeration.BlockAsync(_db, answer.UserId, ct);
        return NoContent();
    }

    // ---------- Скарги ----------

    [HttpGet("complaints")]
    public async Task<ActionResult<PaginatedList<AdminComplaintDto>>> Complaints([FromQuery] ModerationQuery f, CancellationToken ct)
    {
        var (page, size) = Paging(f.Page, f.PageSize);
        var q = _db.Complaints.AsNoTracking().AsQueryable();
        // за замовчуванням показуємо необроблені
        var status = f.Status ?? ModerationStatus.Pending;
        q = q.Where(c => c.Status == status);

        var total = await q.CountAsync(ct);
        var rows = await q.OrderBy(c => c.CreatedAt).Skip((page - 1) * size).Take(size)
            .Include(c => c.Review).Include(c => c.Question)
            .ToListAsync(ct);

        var items = rows.Select(c => c.ReviewId != null
            ? new AdminComplaintDto(c.Id, c.UserId, c.Reason, c.Status, c.CreatedAt, "Review", c.ReviewId, c.Review?.UserId, c.Review?.Comment)
            : new AdminComplaintDto(c.Id, c.UserId, c.Reason, c.Status, c.CreatedAt, "Question", c.QuestionId, c.Question?.UserId, c.Question?.QuestionText)).ToList();

        return new PaginatedList<AdminComplaintDto>(items, total, page, size);
    }

    /// <summary>Accept=true - скаргу визнано: контент видаляється (опційно блокується автор). Accept=false - скаргу відхилено.</summary>
    [HttpPut("complaints/{id:guid}/resolve")]
    public async Task<ActionResult<MessageResponse>> Resolve(Guid id, [FromBody] ResolveComplaintRequest r, CancellationToken ct)
    {
        var complaint = await _db.Complaints.Include(c => c.Review).Include(c => c.Question)
            .FirstOrDefaultAsync(c => c.Id == id, ct);
        if (complaint == null) return Fail(404, "Скаргу не знайдено.");
        if (complaint.Status != ModerationStatus.Pending) return Fail(409, "Скаргу вже оброблено.");

        if (!r.Accept)
        {
            complaint.Status = ModerationStatus.Rejected;
            await _db.SaveChangesAsync(ct);
            return new MessageResponse("Скаргу відхилено.");
        }

        Guid? authorId = null;
        if (complaint.Review != null)
        {
            authorId = complaint.Review.UserId;
            await RemoveReviewAsync(complaint.Review, ct);
        }
        else if (complaint.Question != null)
        {
            authorId = complaint.Question.UserId;
            complaint.Question.IsDeleted = true;
        }

        // усі скарги на цей самий контент вважаються задоволеними
        var siblings = await _db.Complaints
            .Where(c => c.Status == ModerationStatus.Pending
                        && ((complaint.ReviewId != null && c.ReviewId == complaint.ReviewId)
                            || (complaint.QuestionId != null && c.QuestionId == complaint.QuestionId)))
            .ToListAsync(ct);
        foreach (var s in siblings) s.Status = ModerationStatus.Approved;
        complaint.Status = ModerationStatus.Approved;
        await _db.SaveChangesAsync(ct);

        if (r.BlockAuthor && authorId != null) await UserModeration.BlockAsync(_db, authorId.Value, ct);
        return new MessageResponse("Скаргу задоволено, контент видалено.");
    }

    private async Task RemoveReviewAsync(Review review, CancellationToken ct)
    {
        review.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await RatingHelper.RecalculateAsync(_db, review.ProductId, ct);
        await ProductCache.BumpAsync(_cache, ct);
    }
}
