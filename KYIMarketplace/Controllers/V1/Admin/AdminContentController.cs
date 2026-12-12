namespace KYIMarketplace.Controllers.V1.Admin;

/// <summary>Керування контентом: інформаційні сторінки, FAQ, звернення з форми "Напишіть нам".</summary>
[Authorize(Roles = "Admin")]
[Route("api/v1/admin")]
public class AdminContentController : ApiControllerBase
{
    private readonly IApplicationDbContext _db;
    private readonly ICacheService _cache;
    private readonly IEmailService _email;
    private readonly ILogger<AdminContentController> _logger;

    public AdminContentController(IApplicationDbContext db, ICacheService cache, IEmailService email, ILogger<AdminContentController> logger)
    {
        _db = db;
        _cache = cache;
        _email = email;
        _logger = logger;
    }

    // ---------- Інформаційні сторінки ----------

    [HttpGet("pages")]
    public async Task<ActionResult<List<InfoPageDto>>> Pages(CancellationToken ct) =>
        await _db.InfoPages.AsNoTracking().OrderBy(p => p.SortOrder).ThenBy(p => p.TitleUk)
            .Select(ContentMapper.Page).ToListAsync(ct);

    [HttpGet("pages/{id:guid}")]
    public async Task<ActionResult<InfoPageDto>> Page(Guid id, CancellationToken ct)
    {
        var page = await _db.InfoPages.AsNoTracking().Where(p => p.Id == id).Select(ContentMapper.Page).FirstOrDefaultAsync(ct);
        return page == null ? Fail(404, "Сторінку не знайдено.") : page;
    }

    [HttpPost("pages")]
    public async Task<ActionResult<InfoPageDto>> CreatePage([FromBody] InfoPageRequest r, CancellationToken ct)
    {
        var slug = r.Slug.Trim().ToLowerInvariant();
        if (await _db.InfoPages.AnyAsync(p => p.Slug == slug, ct)) return Fail(409, "Сторінка з таким slug вже існує.", "SLUG_TAKEN");

        var page = new InfoPage { Slug = slug };
        Apply(page, r);
        _db.InfoPages.Add(page);
        await _db.SaveChangesAsync(ct);
        await InvalidatePagesAsync(slug, ct);

        return CreatedAtAction(nameof(Page), new { id = page.Id }, await _db.InfoPages.AsNoTracking().Where(p => p.Id == page.Id).Select(ContentMapper.Page).FirstAsync(ct));
    }

    [HttpPut("pages/{id:guid}")]
    public async Task<ActionResult<InfoPageDto>> UpdatePage(Guid id, [FromBody] InfoPageRequest r, CancellationToken ct)
    {
        var page = await _db.InfoPages.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (page == null) return Fail(404, "Сторінку не знайдено.");

        var oldSlug = page.Slug;
        var slug = r.Slug.Trim().ToLowerInvariant();
        if (slug != oldSlug && await _db.InfoPages.AnyAsync(p => p.Slug == slug && p.Id != id, ct))
            return Fail(409, "Сторінка з таким slug вже існує.", "SLUG_TAKEN");

        page.Slug = slug;
        Apply(page, r);
        await _db.SaveChangesAsync(ct);
        await InvalidatePagesAsync(oldSlug, ct);
        await InvalidatePagesAsync(slug, ct);

        return await _db.InfoPages.AsNoTracking().Where(p => p.Id == id).Select(ContentMapper.Page).FirstAsync(ct);
    }

    [HttpDelete("pages/{id:guid}")]
    public async Task<IActionResult> DeletePage(Guid id, CancellationToken ct)
    {
        var page = await _db.InfoPages.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (page == null) return Fail(404, "Сторінку не знайдено.");

        // унікальний індекс slug не враховує видалені записи - slug можна використати знову
        page.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await InvalidatePagesAsync(page.Slug, ct);
        return NoContent();
    }

    // ---------- FAQ ----------

    [HttpGet("faq")]
    public async Task<ActionResult<List<FaqItemDto>>> Faq([FromQuery] FaqCategory? category, CancellationToken ct)
    {
        var q = _db.FaqItems.AsNoTracking();
        if (category != null) q = q.Where(f => f.Category == category);
        return await q.OrderBy(f => f.Category).ThenBy(f => f.SortOrder).Select(ContentMapper.Faq).ToListAsync(ct);
    }

    [HttpPost("faq")]
    public async Task<ActionResult<FaqItemDto>> CreateFaq([FromBody] FaqItemRequest r, CancellationToken ct)
    {
        if (!Enum.IsDefined(r.Category)) return Fail(400, "Невідома категорія.");

        var item = new FaqItem();
        Apply(item, r);
        _db.FaqItems.Add(item);
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync(ContentController.FaqCacheKey, ct);

        return StatusCode(StatusCodes.Status201Created,
            await _db.FaqItems.AsNoTracking().Where(f => f.Id == item.Id).Select(ContentMapper.Faq).FirstAsync(ct));
    }

    [HttpPut("faq/{id:guid}")]
    public async Task<ActionResult<FaqItemDto>> UpdateFaq(Guid id, [FromBody] FaqItemRequest r, CancellationToken ct)
    {
        if (!Enum.IsDefined(r.Category)) return Fail(400, "Невідома категорія.");

        var item = await _db.FaqItems.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (item == null) return Fail(404, "Питання не знайдено.");

        Apply(item, r);
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync(ContentController.FaqCacheKey, ct);

        return await _db.FaqItems.AsNoTracking().Where(f => f.Id == id).Select(ContentMapper.Faq).FirstAsync(ct);
    }

    [HttpDelete("faq/{id:guid}")]
    public async Task<IActionResult> DeleteFaq(Guid id, CancellationToken ct)
    {
        var item = await _db.FaqItems.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (item == null) return Fail(404, "Питання не знайдено.");

        item.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync(ContentController.FaqCacheKey, ct);
        return NoContent();
    }

    // ---------- Звернення "Напишіть нам" ----------

    [HttpGet("contact-messages")]
    public async Task<ActionResult<PaginatedList<ContactMessageDto>>> Messages([FromQuery] ContactMessageQuery f, CancellationToken ct)
    {
        var (page, size) = Paging(f.Page, f.PageSize);
        var q = _db.ContactMessages.AsNoTracking().AsQueryable();

        if (f.Status != null) q = q.Where(m => m.Status == f.Status);
        if (f.Topic != null) q = q.Where(m => m.Topic == f.Topic);

        foreach (var term in SearchHelper.Tokenize(f.Search, 3))
        {
            var pattern = $"%{SearchHelper.EscapeLike(term)}%";
            q = q.Where(m => EF.Functions.ILike(m.Name, pattern) || EF.Functions.ILike(m.Email, pattern)
                             || (m.OrderNumber != null && EF.Functions.ILike(m.OrderNumber, pattern))
                             || EF.Functions.ILike(m.Message, pattern));
        }

        // нові - першими
        var projected = q.OrderBy(m => m.Status).ThenByDescending(m => m.CreatedAt).Select(m => new ContactMessageDto(
            m.Id, m.Name, m.Email, m.OrderNumber,
            _db.Orders.Where(o => o.OrderNumber == m.OrderNumber).Select(o => (Guid?)o.Id).FirstOrDefault(),
            m.Topic, m.Message, m.UserId, m.Status, m.Reply, m.RepliedAt, m.CreatedAt));

        return await PaginatedList<ContactMessageDto>.CreateAsync(projected, page, size, ct);
    }

    [HttpPut("contact-messages/{id:guid}/status")]
    public async Task<ActionResult<MessageResponse>> SetMessageStatus(Guid id, [FromBody] SetContactStatusRequest r, CancellationToken ct)
    {
        if (!Enum.IsDefined(r.Status)) return Fail(400, "Невідомий статус.");

        var message = await _db.ContactMessages.FirstOrDefaultAsync(m => m.Id == id, ct);
        if (message == null) return Fail(404, "Звернення не знайдено.");

        message.Status = r.Status;
        await _db.SaveChangesAsync(ct);
        return new MessageResponse("Статус змінено.");
    }

    /// <summary>Відповідь на звернення: надсилається на email автора, звернення позначається як вирішене.</summary>
    [HttpPost("contact-messages/{id:guid}/reply")]
    public async Task<ActionResult<MessageResponse>> Reply(Guid id, [FromBody] ContactReplyRequest r, CancellationToken ct)
    {
        var message = await _db.ContactMessages.FirstOrDefaultAsync(m => m.Id == id, ct);
        if (message == null) return Fail(404, "Звернення не знайдено.");

        message.Reply = r.Reply.Trim();
        message.RepliedAt = DateTime.UtcNow;
        message.Status = ContactMessageStatus.Resolved;
        await _db.SaveChangesAsync(ct);

        await _email.TrySendAsync(_logger, message.Email, "Відповідь на ваше звернення - KYI Marketplace",
            EmailTemplates.ContactReply(message), ct);

        return new MessageResponse("Відповідь надіслано.");
    }

    // ---------- helpers ----------

    private static void Apply(InfoPage page, InfoPageRequest r)
    {
        page.TitleUk = r.TitleUk.Trim();
        page.TitleEn = string.IsNullOrWhiteSpace(r.TitleEn) ? page.TitleUk : r.TitleEn.Trim();
        page.ContentUk = r.ContentUk;
        page.ContentEn = string.IsNullOrWhiteSpace(r.ContentEn) ? r.ContentUk : r.ContentEn;
        page.SortOrder = r.SortOrder;
        page.IsPublished = r.IsPublished;
    }

    private static void Apply(FaqItem item, FaqItemRequest r)
    {
        item.Category = r.Category;
        item.QuestionUk = r.QuestionUk.Trim();
        item.QuestionEn = string.IsNullOrWhiteSpace(r.QuestionEn) ? item.QuestionUk : r.QuestionEn.Trim();
        item.AnswerUk = r.AnswerUk.Trim();
        item.AnswerEn = string.IsNullOrWhiteSpace(r.AnswerEn) ? item.AnswerUk : r.AnswerEn.Trim();
        item.SortOrder = r.SortOrder;
        item.IsPublished = r.IsPublished;
    }

    private async Task InvalidatePagesAsync(string slug, CancellationToken ct)
    {
        await _cache.RemoveAsync(ContentController.PagesCacheKey, ct);
        await _cache.RemoveAsync($"{ContentController.PagesCacheKey}:{slug}", ct);
    }
}
