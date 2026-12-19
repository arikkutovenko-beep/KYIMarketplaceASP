using System.Security.Cryptography;

namespace KYIMarketplace.Controllers.V1;

/// <summary>Підписка на розсилку з футера сайту.</summary>
[Route("api/v1")]
public class NewsletterController : ApiControllerBase
{
    private readonly IApplicationDbContext _db;
    private readonly IEmailService _email;
    private readonly ILogger<NewsletterController> _logger;
    private readonly IConfiguration _cfg;

    public NewsletterController(IApplicationDbContext db, IEmailService email, ILogger<NewsletterController> logger, IConfiguration cfg)
    {
        _db = db;
        _email = email;
        _logger = logger;
        _cfg = cfg;
    }

    [HttpPost("newsletter/subscribe")]
    public async Task<ActionResult<MessageResponse>> Subscribe([FromBody] NewsletterSubscribeRequest r, CancellationToken ct)
    {
        var email = r.Email.Trim().ToLowerInvariant();
        var subscriber = await _db.NewsletterSubscribers.FirstOrDefaultAsync(s => s.Email == email, ct);

        // лист надсилаємо лише при новій підписці, щоб форму не можна було використати для спаму
        if (subscriber is not { IsActive: true })
        {
            if (subscriber == null)
            {
                subscriber = new NewsletterSubscriber { Email = email, UnsubscribeToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) };
                _db.NewsletterSubscribers.Add(subscriber);
            }

            subscriber.IsActive = true;
            subscriber.SubscribedAt = DateTime.UtcNow;
            subscriber.UnsubscribedAt = null;
            await _db.SaveChangesAsync(ct);

            var link = $"{FrontendUrl(_cfg)}/unsubscribe?token={subscriber.UnsubscribeToken}";
            await _email.TrySendAsync(_logger, email, "Ви підписалися на новини - KYI Marketplace", EmailTemplates.NewsletterWelcome(link), ct);
        }

        // відповідь однакова для нових і наявних адрес - не розкриваємо, хто вже підписаний
        return Ok(new MessageResponse("Дякуємо! Ви підписані на новини."));
    }

    [HttpPost("newsletter/unsubscribe")]
    public async Task<ActionResult<MessageResponse>> Unsubscribe([FromBody] NewsletterUnsubscribeRequest r, CancellationToken ct)
    {
        var token = r.Token.Trim();
        var subscriber = await _db.NewsletterSubscribers.FirstOrDefaultAsync(s => s.UnsubscribeToken == token, ct);
        if (subscriber == null) return Fail(404, "Посилання недійсне.", "INVALID_TOKEN");

        if (subscriber.IsActive)
        {
            subscriber.IsActive = false;
            subscriber.UnsubscribedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
        }

        return Ok(new MessageResponse("Ви відписалися від розсилки."));
    }

    /// <summary>Список підписників для адміністратора.</summary>
    [Authorize(Roles = "Admin")]
    [HttpGet("admin/newsletter")]
    public async Task<ActionResult<PaginatedList<NewsletterSubscriberDto>>> List(
        [FromQuery] bool? isActive, [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var (p, size) = Paging(page, pageSize);
        var q = _db.NewsletterSubscribers.AsNoTracking();
        if (isActive != null) q = q.Where(s => s.IsActive == isActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{SearchHelper.EscapeLike(search.Trim())}%";
            q = q.Where(s => EF.Functions.ILike(s.Email, pattern));
        }

        return await PaginatedList<NewsletterSubscriberDto>.CreateAsync(
            q.OrderByDescending(s => s.SubscribedAt).Select(s => new NewsletterSubscriberDto(s.Id, s.Email, s.IsActive, s.SubscribedAt, s.UnsubscribedAt)),
            p, size, ct);
    }
}
