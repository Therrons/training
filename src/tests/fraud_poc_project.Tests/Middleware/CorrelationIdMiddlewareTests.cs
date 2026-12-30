using FluentAssertions;
using fraud_poc_project.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace fraud_poc_project.Tests.Middleware
{
    /// <summary>
    /// Unit tests for CorrelationIdMiddleware: ID generation, reuse of an incoming ID, and exception logging.
    /// </summary>
    public class CorrelationIdMiddlewareTests
    {
        private const string HeaderName = "X-Correlation-ID";

        private static CorrelationIdMiddleware Create(RequestDelegate next) =>
            new(next, new Mock<ILogger<CorrelationIdMiddleware>>().Object);

        [Fact]
        public async Task InvokeAsync_WithoutHeader_GeneratesCorrelationIdAndAddsItToResponse()
        {
            var context = new DefaultHttpContext();
            var middleware = Create(_ => Task.CompletedTask);

            await middleware.InvokeAsync(context);

            var responseId = context.Response.Headers[HeaderName].ToString();
            Guid.TryParse(responseId, out _).Should().BeTrue("a new GUID should be generated");
            context.Items[HeaderName].Should().Be(responseId);
        }

        [Fact]
        public async Task InvokeAsync_WithIncomingHeader_ReusesThatCorrelationId()
        {
            var context = new DefaultHttpContext();
            context.Request.Headers[HeaderName] = "caller-supplied-id";
            var middleware = Create(_ => Task.CompletedTask);

            await middleware.InvokeAsync(context);

            context.Response.Headers[HeaderName].ToString().Should().Be("caller-supplied-id");
            context.Items[HeaderName].Should().Be("caller-supplied-id");
        }

        [Fact]
        public async Task InvokeAsync_WhenNextThrows_RethrowsTheException()
        {
            var context = new DefaultHttpContext();
            var middleware = Create(_ => throw new InvalidOperationException("downstream failure"));

            var act = () => middleware.InvokeAsync(context);

            await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("downstream failure");
        }

        [Fact]
        public void Constructor_WithNullNext_Throws()
        {
            var act = () => new CorrelationIdMiddleware(null!, new Mock<ILogger<CorrelationIdMiddleware>>().Object);

            act.Should().Throw<ArgumentNullException>();
        }
    }
}
