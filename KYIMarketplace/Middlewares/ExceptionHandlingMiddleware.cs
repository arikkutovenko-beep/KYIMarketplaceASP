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
            _logger.LogWarning(ex, "Database update failed");
            await WriteAsync(context, StatusCodes.Status409Conflict,
                "Конфлікт даних (можливо, запис уже існує або пов'язаний з іншими даними).", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            await WriteAsync(context, StatusCodes.Status401Unauthorized, "Потрібна авторизація.", ex);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception");
            await WriteAsync(context, StatusCodes.Status500InternalServerError, "Внутрішня помилка сервера.", ex);
        }
    }

    private async Task WriteAsync(HttpContext context, int status, string detail, Exception ex)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.Clear();
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";

        var problem = new Microsoft.AspNetCore.Mvc.ProblemDetails
        {
            Status = status,
            Title = "Error",
            Detail = _env.IsDevelopment() ? $"{detail} ({ex.GetType().Name}: {ex.Message})" : detail
        };

        await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
    }
}
