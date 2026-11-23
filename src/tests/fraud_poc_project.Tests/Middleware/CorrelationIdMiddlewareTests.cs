using FluentAssertions;
using fraud_poc_project.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace fraud_poc_project.Tests.Middleware
{
    public class CorrelationIdMiddlewareTests
    {
        private const string HeaderName = "X-Correlation-ID";

        private static CorrelationIdMiddleware Create(RequestDelegate next) =>
            new(next, NullLogger<CorrelationIdMiddleware>.Instance);

        [Fact]
        public void Constructor_NullNext_Throws()
        {
            var act = () => new CorrelationIdMiddleware(null!, NullLogger<CorrelationIdMiddleware>.Instance);

            act.Should().Throw<ArgumentNullException>();
        }

        [Fact]
        public void Constructor_NullLogger_Throws()
        {
            var act = () => new CorrelationIdMiddleware(_ => Task.CompletedTask, null!);

            act.Should().Throw<ArgumentNullException>();
        }

        [Fact]
        public async Task InvokeAsync_WithoutHeader_GeneratesAGuidAndEchoesItInTheResponse()
        {
            var context = new DefaultHttpContext();

            await Create(_ => Task.CompletedTask).InvokeAsync(context);

            var generated = context.Response.Headers[HeaderName].ToString();
            Guid.TryParse(generated, out _).Should().BeTrue();
            context.Items[HeaderName].Should().Be(generated);
        }

        [Fact]
        public async Task InvokeAsync_WithHeader_ReusesTheCallersCorrelationId()
        {
            var context = new DefaultHttpContext();
            context.Request.Headers[HeaderName] = "caller-trace-123";

            await Create(_ => Task.CompletedTask).InvokeAsync(context);

            context.Response.Headers[HeaderName].ToString().Should().Be("caller-trace-123");
            context.Items[HeaderName].Should().Be("caller-trace-123");
        }

        [Fact]
        public async Task InvokeAsync_CallsTheNextMiddleware()
        {
            var context = new DefaultHttpContext();
            var reached = false;

            await Create(_ => { reached = true; return Task.CompletedTask; }).InvokeAsync(context);

            reached.Should().BeTrue();
        }

        [Fact]
        public async Task InvokeAsync_WhenTheNextMiddlewareThrows_RethrowsTheException()
        {
            var context = new DefaultHttpContext();
            var middleware = Create(_ => throw new InvalidOperationException("downstream failure"));

            var act = () => middleware.InvokeAsync(context);

            await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("downstream failure");
        }
    }
}
