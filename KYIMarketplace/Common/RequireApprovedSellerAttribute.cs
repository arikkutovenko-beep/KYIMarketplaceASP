using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.WebUtilities;

namespace KYIMarketplace.Common;

/// <summary>
/// Дозволяє змінювати дані (POST/PUT/PATCH/DELETE) лише продавцю, чий магазин схвалений адміністратором.
/// Читання (GET) доступне завжди - продавець бачить свій кабінет, поки заявка на розгляді.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireApprovedSellerAttribute : Attribute, IAsyncActionFilter
{
    public bool IncludeReads { get; init; }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        if (!IncludeReads && HttpMethods.IsGet(http.Request.Method))
        {
            await next();
            return;
        }

        var userId = Guid.TryParse(http.User.FindFirstValue("sub"), out var id) ? id : (Guid?)null;
        var db = http.RequestServices.GetRequiredService<IApplicationDbContext>();

        var status = await db.Sellers.AsNoTracking()
            .Where(s => s.UserId == userId)
            .Select(s => (SellerStatus?)s.Status)
            .FirstOrDefaultAsync(http.RequestAborted);

        if (status == SellerStatus.Approved)
        {
            await next();
            return;
        }

        var (code, detail) = status switch
        {
            null => ("SELLER_NOT_FOUND", "Профіль продавця не знайдено."),
            SellerStatus.Pending => ("SELLER_PENDING", "Магазин очікує схвалення адміністратором."),
            SellerStatus.Rejected => ("SELLER_REJECTED", "Заявку магазину відхилено. Виправте профіль магазину й подайте повторно."),
            _ => ("SELLER_BLOCKED", "Магазин заблоковано адміністратором.")
        };

        var pd = new ProblemDetails
        {
            Status = StatusCodes.Status403Forbidden,
            Title = ReasonPhrases.GetReasonPhrase(StatusCodes.Status403Forbidden),
            Detail = detail
        };
        pd.Extensions["code"] = code;
        context.Result = new ObjectResult(pd) { StatusCode = StatusCodes.Status403Forbidden };
    }
}
