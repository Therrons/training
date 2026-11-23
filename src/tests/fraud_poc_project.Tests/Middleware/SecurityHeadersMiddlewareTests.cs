using FluentAssertions;
using fraud_poc_project.Middleware;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace fraud_poc_project.Tests.Middleware
{
    public class SecurityHeadersMiddlewareTests
    {
        private static async Task<DefaultHttpContext> Run(bool sendHsts)
        {
            var context = new DefaultHttpContext();
            var middleware = new SecurityHeadersMiddleware(_ => Task.CompletedTask, sendHsts);

            await middleware.InvokeAsync(context);
            return context;
        }

        [Fact]
        public async Task EveryResponse_GetsTheBaseHeaders()
        {
            var context = await Run(sendHsts: false);

            context.Response.Headers["X-Content-Type-Options"].ToString().Should().Be("nosniff");
            context.Response.Headers["X-Frame-Options"].ToString().Should().Be("DENY");
            context.Response.Headers["Referrer-Policy"].ToString().Should().Be("no-referrer");
        }

        [Fact]
        public async Task WithoutTls_NoStrictTransportSecurityHeader()
        {
            var context = await Run(sendHsts: false);

            context.Response.Headers.ContainsKey("Strict-Transport-Security").Should().BeFalse();
        }

        [Fact]
        public async Task WithTls_SendsStrictTransportSecurity()
        {
            var context = await Run(sendHsts: true);

            context.Response.Headers["Strict-Transport-Security"].ToString().Should().StartWith("max-age=31536000");
        }

        [Fact]
        public void Constructor_NullNext_Throws()
        {
            var act = () => new SecurityHeadersMiddleware(null!, sendHsts: false);

            act.Should().Throw<ArgumentNullException>();
        }
    }
}
