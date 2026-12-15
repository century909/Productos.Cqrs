using Serilog.Context;
using System.Diagnostics;

namespace Productos.Cqrs.Api.Middleware
{
    public sealed class RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
    {
        public const string CorrelationIdHeader = "X-Correlation-Id";
        public const string ErrorItemKey = "Request.ErrorSummary";

        private static readonly string[] QuietPaths = ["/scalar", "/openapi"];

        public async Task InvokeAsync(HttpContext context)
        {
            var correlationId = ResolveCorrelationId(context);
            context.Response.Headers[CorrelationIdHeader] = correlationId;

            var request = context.Request;
            var quiet = QuietPaths.Any(p => request.Path.StartsWithSegments(p));

            using (LogContext.PushProperty("CorrelationId", correlationId))
            using (LogContext.PushProperty("RequestHost", request.Host.Value))
            using (LogContext.PushProperty("ClientIp", context.Connection.RemoteIpAddress?.ToString()))
            using (LogContext.PushProperty("UserAgent", request.Headers.UserAgent.ToString()))
            {
                logger.LogDebug("Inicio {RequestMethod} {RequestPath}", request.Method, request.Path.Value);

                var start = Stopwatch.GetTimestamp();
                try
                {
                    await next(context);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "HTTP {RequestMethod} {RequestPath} error sin respuesta controlada en {ElapsedMs:0.0} ms",
                        request.Method, request.Path.Value, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                    throw;
                }

                var status = context.Response.StatusCode;
                var elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                var endpoint = context.GetEndpoint()?.DisplayName;
                var errorSummary = context.Items.TryGetValue(ErrorItemKey, out var e) ? e as string : null;

                var level = status switch
                {
                    >= 500 => LogLevel.Error,
                    >= 400 => LogLevel.Warning,
                    _ => quiet ? LogLevel.Debug : LogLevel.Information
                };

                using (LogContext.PushProperty("Endpoint", endpoint))
                {
                    logger.Log(level,
                        "HTTP {RequestMethod} {RequestPath} respuesta {StatusCode} en {ElapsedMs:0.0} ms {ErrorSummary}",
                        request.Method, request.Path.Value, status, elapsedMs, errorSummary ?? string.Empty);
                }
            }
        }

        private static string ResolveCorrelationId(HttpContext context)
        {
            var incoming = context.Request.Headers[CorrelationIdHeader].ToString();
            
            return !string.IsNullOrWhiteSpace(incoming) && incoming.Length <= 64
                ? incoming
                : Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
        }
    }
}
