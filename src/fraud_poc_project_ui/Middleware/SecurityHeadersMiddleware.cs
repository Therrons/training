using Microsoft.AspNetCore.Http;
using System;
using System.Threading.Tasks;

namespace fraud_poc_project.Middleware
{
    // Adds response headers that stop browsers from guessing content types, framing the API,
    // or leaking the referring URL. HSTS is only sent when the app is served over TLS (release).
    /// <summary>Adds security headers to every response, including HSTS when it is enabled.</summary>
    public class SecurityHeadersMiddleware
    {
        private const long HstsMaxAgeSeconds = 31536000; // one year

        private readonly RequestDelegate _next;
        private readonly bool _sendHsts;

        /// <summary>Creates the middleware; sendHsts controls whether the Strict-Transport-Security header is sent.</summary>
        public SecurityHeadersMiddleware(RequestDelegate next, bool sendHsts)
        {
            _next = next ?? throw new ArgumentNullException(nameof(next));
            _sendHsts = sendHsts;
        }

        /// <summary>Adds the security headers to the response, then calls the next middleware.</summary>
        public Task InvokeAsync(HttpContext context)
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "no-referrer";

            if (_sendHsts)
                headers["Strict-Transport-Security"] = $"max-age={HstsMaxAgeSeconds}; includeSubDomains";

            return _next(context);
        }
    }
}
