using FluentAssertions;
using fraud_poc_project.Controllers;
using fraud_poc_project.Interfaces;
using fraud_poc_project_repo.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace fraud_poc_project.Tests.Controllers
{
    /// <summary>
    /// Edge cases for the login endpoint: a missing request body and a lockout that ends within a minute.
    /// </summary>
    public class FraudControllerLoginEdgeTests
    {
        private readonly Mock<IJwtService> _mockJwtService = new();
        private readonly Mock<IMetricsService> _mockMetricsService = new();
        private readonly Mock<ILoginAttemptTracker> _mockLoginTracker = new();
        private readonly FraudController _controller;

        public FraudControllerLoginEdgeTests()
        {
            _controller = new FraudController(
                new Mock<IFraudRepository>().Object,
                _mockJwtService.Object,
                _mockMetricsService.Object,
                new Mock<ILogger<FraudController>>().Object,
                _mockLoginTracker.Object)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };
        }

        [Fact]
        public void Login_WithNullRequestBody_Returns400()
        {
            var result = _controller.Login(null!);

            _ = result.Should().BeOfType<BadRequestObjectResult>();
            _mockJwtService.Verify(j => j.GenerateToken(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public void Login_WithUsernameButNoPassword_Returns400()
        {
            var result = _controller.Login(new LoginRequest { Username = "fraud-analyst", Password = string.Empty });

            _ = result.Should().BeOfType<BadRequestObjectResult>();
            _mockJwtService.Verify(j => j.GenerateToken(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public void Login_WithPasswordButNoUsername_Returns400()
        {
            var result = _controller.Login(new LoginRequest { Username = "   ", Password = "secret" });

            _ = result.Should().BeOfType<BadRequestObjectResult>();
            _mockJwtService.Verify(j => j.GenerateToken(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public void Login_WhenLockoutEndsWithinAMinute_ReturnsMinimumRetryAfterOf60Seconds()
        {
            var lockedUntil = DateTimeOffset.UtcNow.AddSeconds(10);
            _mockLoginTracker
                .Setup(t => t.IsLockedOut("fraud-analyst", out lockedUntil))
                .Returns(true);

            var result = _controller.Login(new LoginRequest { Username = "fraud-analyst", Password = "secret" });

            _ = result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(429);
            _controller.Response.Headers["Retry-After"].ToString().Should().Be("60");
        }
    }
}
