using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using System;
using System.Threading.Tasks;

namespace fraud_poc_project.Middleware
{
    // Middleware for adding and propagating correlation IDs across the request pipeline.
    // Enables distributed tracing of requests through multiple services.
    /// <summary>Reads or creates an X-Correlation-ID for each request, returns it in the response, and adds it to the logging scope.</summary>
    public class CorrelationIdMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<CorrelationIdMiddleware> _logger;
        private const string CorrelationIdHeaderName = "X-Correlation-ID";

        /// <summary>Creates the middleware with the next request delegate and logger.</summary>
        public CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
        {
            _next = next ?? throw new ArgumentNullException(nameof(next));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>Sets the correlation ID for the request, calls the next middleware, and logs any exception with the ID.</summary>
        public async Task InvokeAsync(HttpContext context)
        {
            // Try to get correlation ID from request header, otherwise generate new one
            var correlationId = context.Request.Headers.TryGetValue(CorrelationIdHeaderName, out var correlationIdValue)
                ? correlationIdValue.ToString()
                : Guid.NewGuid().ToString();

            // Store in HttpContext items for access throughout request
            context.Items[CorrelationIdHeaderName] = correlationId;

            // Add to response headers
            context.Response.Headers.Append(CorrelationIdHeaderName, correlationId);

            // Add to log context for structured logging
            using (_logger.BeginScope(new { CorrelationId = correlationId }))
            {
                try
                {
                    await _next(context).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Exception occurred. CorrelationId: {CorrelationId}", correlationId);
                    throw;
                }
            }
        }
    }

    /// <summary>Extension methods for adding the correlation ID middleware.</summary>
    public static class CorrelationIdExtensions
    {
        /// <summary>Adds the correlation ID middleware to the request pipeline.</summary>
        public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder app)
        {
            return app.UseMiddleware<CorrelationIdMiddleware>();
        }
    }
}
