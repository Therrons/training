using fraud_poc_project.CustomAttributes;
using Microsoft.AspNetCore.Http;
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace fraud_poc_project.Middleware
{
    // Rejects requests to [ValidateXss] endpoints whose path, query string or body look like markup.
    /// <summary>Rejects requests to endpoints marked with ValidateXss when the path, query string or body looks like markup, returning 400.</summary>
    public class CheckForXssMiddleware
    {
        private const string FlagHeader = "XXSValidation";
        private const string FlagMessage = "Failed - Potential XSS attack";

        private readonly RequestDelegate _next;

        /// <summary>Creates the middleware with the next request delegate in the pipeline.</summary>
        public CheckForXssMiddleware(RequestDelegate next)
        {
            _next = next ?? throw new ArgumentNullException(nameof(next));
        }

        /// <summary>Checks the request when its endpoint requires XSS validation, then either returns 400 or calls the next middleware.</summary>
        public async Task InvokeAsync(HttpContext context)
        {
            var validate = context.GetEndpoint()?.Metadata.GetMetadata<ValidateXssAttribute>() != null;

            if (validate && await ContainsMarkupAsync(context).ConfigureAwait(false))
            {
                context.Response.Headers[FlagHeader] = FlagMessage;
                context.Response.StatusCode = (int)HttpStatusCode.BadRequest;
                return;
            }

            await _next(context).ConfigureAwait(false);
        }

        private static async Task<bool> ContainsMarkupAsync(HttpContext context)
        {
            var request = context.Request;

            if (XSSValidation.IsPotentialXSS(request.Path.Value ?? string.Empty))
                return true;

            // The query string is URL-decoded first, so encoded markup such as %3Cscript is caught
            var query = WebUtility.UrlDecode(request.QueryString.Value ?? string.Empty);
            if (XSSValidation.IsPotentialXSS(query))
                return true;

            return XSSValidation.IsPotentialXSS(await ReadBodyAsync(request).ConfigureAwait(false));
        }

        // Buffers the body so the endpoint can still read it after this check
        private static async Task<string> ReadBodyAsync(HttpRequest request)
        {
            var buffer = new MemoryStream();
            await request.Body.CopyToAsync(buffer).ConfigureAwait(false);
            buffer.Position = 0;
            request.Body = buffer;

            using var reader = new StreamReader(buffer, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            var content = await reader.ReadToEndAsync().ConfigureAwait(false);

            buffer.Position = 0;
            return content;
        }
    }

    /// <summary>Detects markup in request values that could be used for cross-site scripting.</summary>
    public static class XSSValidation
    {
        private static readonly char[] RedFlagChars = { '<', '&', '%' };

        private static bool IsAtoZ(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
        }

        /// <summary>Returns true if the string contains a tag, HTML comment, or encoded tag start that could be used for XSS.</summary>
        public static bool IsPotentialXSS(string s)
        {
            var strLen = s.Length - 1;

            for (int i = 0; ;)
            {
                // Look for the start of one of our patterns
                var n = s.IndexOfAny(RedFlagChars, i);

                // If not found, the string is safe
                if (n < 0) return false;

                // If it's the last char, it's safe
                if (n == strLen) return false;

                switch (s[n])
                {
                    case '<':
                        // If the < is followed by a letter or '!', it's unsafe (looks like a tag or HTML comment)
                        if (IsAtoZ(s[n + 1]) || s[n + 1] == '!' || s[n + 1] == '/' || s[n + 1] == '?') return true;
                        break;

                    case '&':
                        // If the & is followed by a #, it's unsafe (e.g. S)
                        if (s[n + 1] == '#') return true;
                        break;

                    case '%':
                        // If the % is followed by '3C', then this may be a HTML Encoded string - which is a '<'
                        if ((n + 4) < strLen)
                        {
                            var startTag = s.AsSpan(n, 3); // compared ignoring case, so %3c and %3C both match
                            return startTag.Equals("%3c", StringComparison.OrdinalIgnoreCase) && (IsAtoZ(s[n + 3]) || s[n + 3] == '!' || s[n + 3] == '/' || s[n + 3] == '?');
                        }
                        return false;
                }
                i++;
                if (i >= strLen) break;
            }
            return false;
        }
    }
}
