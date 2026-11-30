using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Threading.RateLimiting;

namespace fraud_poc_project.Configuration
{
    /// <summary>
    /// Limits how large a request body can be and how often one client can call the API.
    /// Settings are read from the RequestProtection section of appsettings.json.
    /// </summary>
    public static class RequestProtectionConfiguration
    {
        /// <summary>
        /// Name of the rate limiting policy applied to the login endpoint.
        /// </summary>
        public const string LoginPolicy = "login";

        /// <summary>
        /// Default maximum request body size in bytes (64 KB).
        /// </summary>
        public const long DefaultMaxRequestBodyBytes = 64 * 1024;
        /// <summary>
        /// Default number of API requests a client may make per minute.
        /// </summary>
        public const int DefaultApiRequestsPerMinute = 120;
        /// <summary>
        /// Default number of login attempts a client may make per minute.
        /// </summary>
        public const int DefaultLoginAttemptsPerMinute = 10;

        /// <summary>
        /// Configures the request body size limit and the global and login rate limiters.
        /// </summary>
        public static void AddRequestProtection(this WebApplicationBuilder builder)
        {
            var section = builder.Configuration.GetSection("RequestProtection");
            var maxBodyBytes = section.GetValue<long?>("MaxRequestBodyBytes") ?? DefaultMaxRequestBodyBytes;
            var apiPerMinute = section.GetValue<int?>("ApiRequestsPerMinute") ?? DefaultApiRequestsPerMinute;
            var loginPerMinute = section.GetValue<int?>("LoginAttemptsPerMinute") ?? DefaultLoginAttemptsPerMinute;

            // Requests with a larger body are rejected by the server before any code runs
            builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = maxBodyBytes);

            builder.Services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

                // Every endpoint is limited per client address
                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    RateLimitPartition.GetFixedWindowLimiter(ClientKey(context), _ => FixedWindow(apiPerMinute)));

                // Login is limited more tightly to slow down password guessing
                options.AddPolicy(LoginPolicy, context =>
                    RateLimitPartition.GetFixedWindowLimiter(ClientKey(context), _ => FixedWindow(loginPerMinute)));
            });
        }

        /// <summary>
        /// The client address after forwarded headers have been applied, or "unknown" when there is none
        /// </summary>
        public static string ClientKey(HttpContext context) =>
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        /// <summary>
        /// Creates fixed window rate limiter options with the given permit limit, a one-minute window and no queueing.
        /// </summary>
        public static FixedWindowRateLimiterOptions FixedWindow(int permitLimit) => new()
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst
        };
    }
}
