namespace KYIMarketplace.Controllers.V1;

/// <summary>Питання покупців до товару та відповіді (продавця або інших користувачів).</summary>
[Route("api/v1")]
public class QuestionsController : ApiControllerBase
{
    private readonly IApplicationDbContext _db;
    private readonly IConfiguration _cfg;

    public QuestionsController(IApplicationDbContext db, IConfiguration cfg)
    {
        _db = db;
        _cfg = cfg;
    }

    private ModerationStatus InitialStatus =>
        _cfg.GetValue("Moderation:RequireApproval", false) ? ModerationStatus.Pending : ModerationStatus.Approved;

    [HttpGet("products/{productId:guid}/questions")]
    public async Task<ActionResult<PaginatedList<QuestionDto>>> List(
        Guid productId, [FromQuery] int page = 1, [FromQuery] int pageSize = 10, CancellationToken ct = default)
    {
        var (p, size) = Paging(page, pageSize, 50);

        var q = _db.ProductQuestions.AsNoTracking()
            .Where(x => x.ProductId == productId && x.Status == ModerationStatus.Approved);

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(x => x.CreatedAt).Skip((p - 1) * size).Take(size)
            .Select(x => new
            {
                x.Id,
                x.ProductId,
                x.User.FirstName,
                x.QuestionText,
                x.CreatedAt,
                Answers = x.Answers
                    .Where(a => a.Status == ModerationStatus.Approved)
                    .OrderBy(a => a.CreatedAt)
                    .Select(a => new { a.Id, a.User.FirstName, a.AnswerText, a.IsSellerAnswer, a.CreatedAt })
                    .ToList()
            })
            .ToListAsync(ct);

        var items = rows.Select(x => new QuestionDto(x.Id, x.ProductId, x.FirstName, x.QuestionText, x.CreatedAt,
            x.Answers.Select(a => new AnswerDto(a.Id, a.FirstName, a.AnswerText, a.IsSellerAnswer, a.CreatedAt)).ToList())).ToList();

        return new PaginatedList<QuestionDto>(items, total, p, size);
    }

    [Authorize]
    [HttpPost("products/{productId:guid}/questions")]
    public async Task<ActionResult<MessageResponse>> Ask(Guid productId, [FromBody] QuestionRequest r, CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        if (await IsBlockedAsync(uid, ct)) return Fail(403, "Ви не можете ставити питання.", "USER_BLOCKED");
        if (!await _db.Products.AnyAsync(p => p.Id == productId && p.IsActive && p.Seller.Status == SellerStatus.Approved, ct)) return Fail(404, "Товар не знайдено.");

        _db.ProductQuestions.Add(new ProductQuestion
        {
            ProductId = productId,
            UserId = uid,
            QuestionText = r.Text.Trim(),
            Status = InitialStatus
        });
        await _db.SaveChangesAsync(ct);

        return StatusCode(StatusCodes.Status201Created, new MessageResponse(
            InitialStatus == ModerationStatus.Pending ? "Питання надіслано на модерацію." : "Питання опубліковано."));
    }

    [Authorize]
    [HttpPost("questions/{questionId:guid}/answers")]
    public async Task<ActionResult<MessageResponse>> Answer(Guid questionId, [FromBody] QuestionRequest r, CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        if (await IsBlockedAsync(uid, ct)) return Fail(403, "Ви не можете відповідати.", "USER_BLOCKED");

        var question = await _db.ProductQuestions.AsNoTracking()
            .Where(x => x.Id == questionId && x.Status == ModerationStatus.Approved)
            .Select(x => new { x.Id, SellerUserId = x.Product.Seller.UserId })
            .FirstOrDefaultAsync(ct);
        if (question == null) return Fail(404, "Питання не знайдено.");

        _db.QuestionAnswers.Add(new QuestionAnswer
        {
            QuestionId = questionId,
            UserId = uid,
            AnswerText = r.Text.Trim(),
            IsSellerAnswer = question.SellerUserId == uid, // відповідь власника товару позначається як "від продавця"
            Status = InitialStatus
        });
        await _db.SaveChangesAsync(ct);

        return StatusCode(StatusCodes.Status201Created, new MessageResponse(
            InitialStatus == ModerationStatus.Pending ? "Відповідь надіслано на модерацію." : "Відповідь опубліковано."));
    }

    [Authorize]
    [HttpPost("questions/{questionId:guid}/complaints")]
    public async Task<IActionResult> Complain(Guid questionId, [FromBody] ComplaintRequest r, CancellationToken ct)
    {
        var uid = CurrentUserId!.Value;
        var question = await _db.ProductQuestions.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == questionId && x.Status == ModerationStatus.Approved, ct);
        if (question == null) return Fail(404, "Питання не знайдено.");
        if (question.UserId == uid) return Fail(400, "Не можна скаржитись на власне питання.");

        if (await _db.Complaints.AnyAsync(c => c.QuestionId == questionId && c.UserId == uid && c.Status == ModerationStatus.Pending, ct))
            return Fail(409, "Ви вже надіслали скаргу.");

        _db.Complaints.Add(new Complaint { UserId = uid, QuestionId = questionId, Reason = r.Reason.Trim() });
        await _db.SaveChangesAsync(ct);
        return StatusCode(StatusCodes.Status201Created, new MessageResponse("Скаргу надіслано на модерацію."));
    }

    private Task<bool> IsBlockedAsync(Guid userId, CancellationToken ct) =>
        _db.Users.AnyAsync(u => u.Id == userId && u.IsBlocked, ct);
}
