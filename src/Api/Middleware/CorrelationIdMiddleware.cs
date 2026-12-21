using System.Text.RegularExpressions;
using Serilog.Context;

namespace CompanyDocs.Api.Middleware;

/// <summary>Сквозной идентификатор запроса: берётся из X-Correlation-ID или генерируется, попадает в логи и ответ.</summary>
public sealed partial class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string Header = "X-Correlation-ID";
    public const string ItemKey = "CorrelationId";

    [GeneratedRegex("^[A-Za-z0-9\\-_.]{1,64}$")]
    private static partial Regex Valid();

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[Header].ToString();
        var id = Valid().IsMatch(incoming) ? incoming : Guid.NewGuid().ToString("N");
        context.Items[ItemKey] = id;
        // OnStarting: ExceptionHandler очищает заголовки, поэтому выставляем идентификатор в момент отправки ответа.
        context.Response.OnStarting(() => { context.Response.Headers[Header] = id; return Task.CompletedTask; });
        using (LogContext.PushProperty("CorrelationId", id))
            await next(context);
    }
}

/// <summary>Базовые защитные заголовки; ответы API не кэшируются.</summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var h = context.Response.Headers;
            h["X-Content-Type-Options"] = "nosniff";
            h["Referrer-Policy"] = "no-referrer";
            h["X-Frame-Options"] = "DENY";
            if (context.Request.Path.StartsWithSegments("/api")) h["Cache-Control"] = "no-store";
            return Task.CompletedTask;
        });
        return next(context);
    }
}
