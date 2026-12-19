using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace KYIMarketplace.Middlewares;

public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;
    private readonly IHostEnvironment _env;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger, IHostEnvironment env)
    {
        _next = next;
        _logger = logger;
        _env = env;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            context.Response.StatusCode = 499; // клієнт перервав запит
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Database update failed. Incident {IncidentId}", IncidentId(context));
            await WriteAsync(context, StatusCodes.Status409Conflict,
                "Конфлікт даних (можливо, запис уже існує або пов'язаний з іншими даними).", "DATA_CONFLICT", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            await WriteAsync(context, StatusCodes.Status401Unauthorized, "Потрібна авторизація.", "UNAUTHORIZED", ex);
        }
        catch (Exception ex)
        {
            // incidentId потрапляє і в лог, і у відповідь - користувач бачить його на сторінці 500,
            // а розробник знаходить за ним запис у логах
            _logger.LogError(ex, "Unhandled exception. Incident {IncidentId} {Method} {Path}",
                IncidentId(context), context.Request.Method, context.Request.Path);
            await WriteAsync(context, StatusCodes.Status500InternalServerError,
                "Внутрішня помилка сервера. Спробуйте ще раз за хвилину.", "INTERNAL_ERROR", ex);
        }
    }

    /// <summary>Короткий ідентифікатор інциденту (INC-XXXX-XXXX), стабільний у межах запиту.</summary>
    public static string IncidentId(HttpContext context)
    {
        if (context.Items.TryGetValue(IncidentKey, out var existing) && existing is string id) return id;

        var hex = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(System.Diagnostics.Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier)));
        id = $"INC-{hex[..4]}-{hex[4..8]}";
        context.Items[IncidentKey] = id;
        return id;
    }

    private const string IncidentKey = "kyi.incidentId";

    private async Task WriteAsync(HttpContext context, int status, string detail, string code, Exception ex)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.Clear();
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";

        detail = MessageTranslator.ForRequest(context, detail);
        var problem = new Microsoft.AspNetCore.Mvc.ProblemDetails
        {
            Status = status,
            Title = "Error",
            Detail = _env.IsDevelopment() ? $"{detail} ({ex.GetType().Name}: {ex.Message})" : detail,
            Instance = context.Request.Path
        };
        problem.Extensions["code"] = code;
        problem.Extensions["incidentId"] = IncidentId(context);
        problem.Extensions["traceId"] = System.Diagnostics.Activity.Current?.Id ?? context.TraceIdentifier;
        problem.Extensions["timestamp"] = DateTime.UtcNow;

        await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
    }
}
