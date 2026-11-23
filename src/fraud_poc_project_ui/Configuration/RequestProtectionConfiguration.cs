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
    // Limits how large a request body can be and how often one client can call the API.
    // Settings are read from the RequestProtection section of appsettings.json.
    public static class RequestProtectionConfiguration
    {
        public const string LoginPolicy = "login";

        public const long DefaultMaxRequestBodyBytes = 64 * 1024;
        public const int DefaultApiRequestsPerMinute = 120;
        public const int DefaultLoginAttemptsPerMinute = 10;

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

        // The client address after forwarded headers have been applied, or "unknown" when there is none
        public static string ClientKey(HttpContext context) =>
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        public static FixedWindowRateLimiterOptions FixedWindow(int permitLimit) => new()
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst
        };
    }
}
