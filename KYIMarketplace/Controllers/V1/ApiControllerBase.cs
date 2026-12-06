using Microsoft.AspNetCore.WebUtilities;

namespace KYIMarketplace.Controllers.V1;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    protected Guid? CurrentUserId =>
        Guid.TryParse(User.FindFirstValue("sub"), out var id) ? id : null;

    /// <summary>ProblemDetails з необов'язковим машинним кодом помилки (extensions.code).</summary>
    protected ObjectResult Fail(int status, string detail, string? code = null)
    {
        var pd = new ProblemDetails
        {
            Status = status,
            Title = ReasonPhrases.GetReasonPhrase(status),
            Detail = detail
        };
        if (code != null) pd.Extensions["code"] = code;

        return new ObjectResult(pd) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }

    protected static (int Page, int Size) Paging(int page, int size, int max = 100) =>
        (Math.Max(page, 1), Math.Clamp(size, 1, max));

    protected string FrontendUrl(IConfiguration cfg) =>
        (cfg["Frontend:BaseUrl"] ?? "http://localhost:3000").TrimEnd('/');
}
