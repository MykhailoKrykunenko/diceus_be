using ClaimsModule.API.Services;

namespace ClaimsModule.API.Infrastructure;

/// <summary>
/// Guarantees every request has an X-Correlation-Id (kept from the caller if it is a GUID, generated
/// otherwise), echoes it on the response and adds it to the log scope. Audit rows pick it up (spec 14.2).
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var header = HttpRequestContext.CorrelationHeader;
        if (!Guid.TryParse(context.Request.Headers[header].FirstOrDefault(), out var correlationId))
        {
            correlationId = Guid.NewGuid();
            context.Request.Headers[header] = correlationId.ToString();
        }

        context.Response.OnStarting(() =>
        {
            context.Response.Headers[header] = correlationId.ToString();
            return Task.CompletedTask;
        });

        using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlationId }))
        {
            await next(context);
        }
    }
}
