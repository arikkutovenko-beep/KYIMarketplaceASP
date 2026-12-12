namespace KYIMarketplace.Controllers.V1;

/// <summary>
/// Публічний контент: інформаційні сторінки (про компанію, доставка й оплата, повернення, контакти, умови,
/// конфіденційність), FAQ за категоріями та форма "Напишіть нам". Тексти редагує адміністратор
/// (AdminContentController), фронтенд лише відображає їх.
/// </summary>
[Route("api/v1")]
public class ContentController : ApiControllerBase
{
    public const string PagesCacheKey = "content:pages";
    public const string FaqCacheKey = "content:faq";

    private const int MaxMessagesPerHour = 5;

    private readonly IApplicationDbContext _db;
    private readonly ICacheService _cache;
    private readonly IEmailService _email;
    private readonly IConfiguration _cfg;
    private readonly ILogger<ContentController> _logger;

    public ContentController(IApplicationDbContext db, ICacheService cache, IEmailService email, IConfiguration cfg,
        ILogger<ContentController> logger)
    {
        _db = db;
        _cache = cache;
        _email = email;
        _cfg = cfg;
        _logger = logger;
    }

    // ---------- Інформаційні сторінки ----------

    /// <summary>Список опублікованих сторінок (для меню/футера).</summary>
    [HttpGet("pages")]
    public async Task<ActionResult<List<InfoPageListItemDto>>> Pages(CancellationToken ct)
    {
        var cached = await _cache.GetAsync<List<InfoPageListItemDto>>(PagesCacheKey, ct);
        if (cached != null) return cached;

        var list = await _db.InfoPages.AsNoTracking()
            .Where(p => p.IsPublished)
            .OrderBy(p => p.SortOrder).ThenBy(p => p.TitleUk)
            .Select(p => new InfoPageListItemDto(p.Slug, p.TitleUk, p.TitleEn, p.SortOrder))
            .ToListAsync(ct);

        await _cache.SetAsync(PagesCacheKey, list, TimeSpan.FromMinutes(30), ct);
        return list;
    }

    [HttpGet("pages/{slug}")]
    public async Task<ActionResult<InfoPageDto>> Page(string slug, CancellationToken ct)
    {
        var key = $"{PagesCacheKey}:{slug.ToLowerInvariant()}";
        var cached = await _cache.GetAsync<InfoPageDto>(key, ct);
        if (cached != null) return cached;

        var page = await _db.InfoPages.AsNoTracking()
            .Where(p => p.Slug == slug && p.IsPublished)
            .Select(ContentMapper.Page)
            .FirstOrDefaultAsync(ct);
        if (page == null) return Fail(404, "Сторінку не знайдено.");

        await _cache.SetAsync(key, page, TimeSpan.FromMinutes(30), ct);
        return page;
    }

    // ---------- FAQ ----------

    /// <summary>FAQ, згруповані за категоріями. category - лише одна категорія; q - пошук за текстом питання/відповіді.</summary>
    [HttpGet("faq")]
    public async Task<ActionResult<List<FaqGroupDto>>> Faq([FromQuery] FaqCategory? category, [FromQuery] string? q, CancellationToken ct)
    {
        var all = await _cache.GetAsync<List<FaqItemDto>>(FaqCacheKey, ct);
        if (all == null)
        {
            all = await _db.FaqItems.AsNoTracking()
                .Where(f => f.IsPublished)
                .OrderBy(f => f.Category).ThenBy(f => f.SortOrder)
                .Select(ContentMapper.Faq)
                .ToListAsync(ct);
            await _cache.SetAsync(FaqCacheKey, all, TimeSpan.FromMinutes(30), ct);
        }

        IEnumerable<FaqItemDto> items = all;
        if (category != null) items = items.Where(f => f.Category == category);

        var text = q?.Trim();
        if (!string.IsNullOrEmpty(text))
        {
            items = items.Where(f =>
                f.QuestionUk.Contains(text, StringComparison.OrdinalIgnoreCase) || f.QuestionEn.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                f.AnswerUk.Contains(text, StringComparison.OrdinalIgnoreCase) || f.AnswerEn.Contains(text, StringComparison.OrdinalIgnoreCase));
        }

        return items.GroupBy(f => f.Category)
            .OrderBy(g => g.Key)
            .Select(g => new FaqGroupDto(g.Key, g.ToList()))
            .ToList();
    }

    // ---------- Форма "Напишіть нам" ----------

    /// <summary>Звернення до підтримки. Доступне гостям; для авторизованого користувача звернення прив'язується до акаунта.</summary>
    [HttpPost("contact")]
    public async Task<ActionResult<MessageResponse>> Contact([FromBody] ContactMessageRequest r, CancellationToken ct)
    {
        if (!Enum.IsDefined(r.Topic)) return Fail(400, "Невідома тема звернення.");

        var email = r.Email.Trim().ToLowerInvariant();

        // простий захист від спаму: не більше N звернень з однієї адреси за годину
        var hourAgo = DateTime.UtcNow.AddHours(-1);
        if (await _db.ContactMessages.CountAsync(m => m.Email == email && m.CreatedAt >= hourAgo, ct) >= MaxMessagesPerHour)
            return Fail(429, "Забагато звернень. Спробуйте пізніше.", "TOO_MANY_MESSAGES");

        var message = new ContactMessage
        {
            Name = r.Name.Trim(),
            Email = email,
            OrderNumber = string.IsNullOrWhiteSpace(r.OrderNumber) ? null : r.OrderNumber.Trim().ToUpperInvariant(),
            Topic = r.Topic,
            Message = r.Message.Trim(),
            UserId = CurrentUserId
        };
        _db.ContactMessages.Add(message);
        await _db.SaveChangesAsync(ct);

        await _email.TrySendAsync(_logger, email, "Ми отримали ваше звернення - KYI Marketplace",
            EmailTemplates.ContactReceived(message), ct);

        var supportEmail = _cfg["Support:Email"];
        if (!string.IsNullOrWhiteSpace(supportEmail))
        {
            await _email.TrySendAsync(_logger, supportEmail, $"Нове звернення: {message.Topic} - {message.Name}",
                EmailTemplates.ContactForSupport(message), ct);
        }

        return StatusCode(StatusCodes.Status201Created,
            new MessageResponse("Дякуємо! Ми відповімо на вашу пошту протягом 24 годин."));
    }
}

public static class ContentMapper
{
    public static readonly System.Linq.Expressions.Expression<Func<InfoPage, InfoPageDto>> Page = p =>
        new InfoPageDto(p.Id, p.Slug, p.TitleUk, p.TitleEn, p.ContentUk, p.ContentEn, p.SortOrder, p.IsPublished, p.UpdatedAt ?? p.CreatedAt);

    public static readonly System.Linq.Expressions.Expression<Func<FaqItem, FaqItemDto>> Faq = f =>
        new FaqItemDto(f.Id, f.Category, f.QuestionUk, f.QuestionEn, f.AnswerUk, f.AnswerEn, f.SortOrder, f.IsPublished);
}
