using FluentAssertions;
using fraud_poc_project.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace fraud_poc_project.Tests.Middleware
{
    /// <summary>
    /// Constructor guard for CorrelationIdMiddleware: both dependencies are required.
    /// </summary>
    public class CorrelationIdConstructorTests
    {
        [Fact]
        public void Constructor_WithNullLogger_ThrowsArgumentNullException()
        {
            RequestDelegate next = _ => Task.CompletedTask;

            var act = () => new CorrelationIdMiddleware(next, null!);

            act.Should().Throw<ArgumentNullException>();
        }

        [Fact]
        public void Constructor_WithNullNext_ThrowsArgumentNullException()
        {
            var act = () => new CorrelationIdMiddleware(null!, new Mock<ILogger<CorrelationIdMiddleware>>().Object);

            act.Should().Throw<ArgumentNullException>();
        }
    }
}
