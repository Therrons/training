using FluentAssertions;
using fraud_poc_project.CustomAttributes;
using fraud_poc_project.Middleware;
using Microsoft.AspNetCore.Http;
using System.Text;
using Xunit;

namespace fraud_poc_project.Tests.Middleware
{
    /// <summary>
    /// Unit tests for CheckForXssMiddleware. Each test builds an HttpContext directly, so no server is started.
    /// </summary>
    public class CheckForXssMiddlewareTests
    {
        private static DefaultHttpContext CreateContext(bool withValidateXssAttribute)
        {
            var context = new DefaultHttpContext();
            var metadata = withValidateXssAttribute
                ? new EndpointMetadataCollection(new ValidateXssAttribute())
                : EndpointMetadataCollection.Empty;
            context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, metadata, "test"));
            context.Request.Path = "/api/fraud/events";
            return context;
        }

        private static (CheckForXssMiddleware middleware, Func<bool> nextWasCalled) CreateMiddleware()
        {
            var called = false;
            RequestDelegate next = _ =>
            {
                called = true;
                return Task.CompletedTask;
            };
            return (new CheckForXssMiddleware(next), () => called);
        }

        [Fact]
        public async Task InvokeAsync_WithNoEndpoint_CallsNext()
        {
            var context = new DefaultHttpContext();
            context.Request.Path = "/api/fraud/events";
            var (middleware, nextWasCalled) = CreateMiddleware();

            await middleware.InvokeAsync(context);

            nextWasCalled().Should().BeTrue();
        }

        [Fact]
        public async Task InvokeAsync_EndpointWithoutAttribute_SkipsCheckAndCallsNext()
        {
            var context = CreateContext(withValidateXssAttribute: false);
            context.Request.QueryString = new QueryString("?q=%3Cscript%3E");
            var (middleware, nextWasCalled) = CreateMiddleware();

            await middleware.InvokeAsync(context);

            nextWasCalled().Should().BeTrue("endpoints without [ValidateXss] are not checked");
            context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        }

        [Fact]
        public async Task InvokeAsync_CleanRequest_CallsNext()
        {
            var context = CreateContext(withValidateXssAttribute: true);
            context.Request.QueryString = new QueryString("?customerId=CUST-001");
            context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("{\"amount\": 100}"));
            var (middleware, nextWasCalled) = CreateMiddleware();

            await middleware.InvokeAsync(context);

            nextWasCalled().Should().BeTrue();
            context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        }

        [Fact]
        public async Task InvokeAsync_XssInPath_Returns400AndDoesNotCallNext()
        {
            var context = CreateContext(withValidateXssAttribute: true);
            context.Request.Path = "/api/<script>alert(1)</script>";
            var (middleware, nextWasCalled) = CreateMiddleware();

            await middleware.InvokeAsync(context);

            nextWasCalled().Should().BeFalse();
            context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
            context.Response.Headers["XXSValidation"].ToString().Should().Be("Failed - Potential XSS attack");
        }

        [Fact]
        public async Task InvokeAsync_XssInQueryString_Returns400()
        {
            var context = CreateContext(withValidateXssAttribute: true);
            context.Request.QueryString = new QueryString("?customerId=%3Cscript%3E");
            var (middleware, nextWasCalled) = CreateMiddleware();

            await middleware.InvokeAsync(context);

            nextWasCalled().Should().BeFalse();
            context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        }

        [Fact]
        public async Task InvokeAsync_XssInBody_Returns400()
        {
            var context = CreateContext(withValidateXssAttribute: true);
            context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("{\"note\": \"<img src=x onerror=alert(1)>\"}"));
            var (middleware, nextWasCalled) = CreateMiddleware();

            await middleware.InvokeAsync(context);

            nextWasCalled().Should().BeFalse();
            context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        }

        [Fact]
        public async Task InvokeAsync_CleanBody_IsReadableByNextMiddleware()
        {
            var context = CreateContext(withValidateXssAttribute: true);
            const string payload = "{\"amount\": 100}";
            context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(payload));

            string? seenByNext = null;
            RequestDelegate next = async ctx =>
            {
                using var reader = new StreamReader(ctx.Request.Body, Encoding.UTF8, leaveOpen: true);
                seenByNext = await reader.ReadToEndAsync();
            };

            await new CheckForXssMiddleware(next).InvokeAsync(context);

            seenByNext.Should().Be(payload, "the middleware must rewind the body after reading it");
        }
    }
}
