using FluentAssertions;
using fraud_poc_project.Controllers;
using fraud_poc_project.Exceptions;
using fraud_poc_project.Interfaces;
using fraud_poc_project_repo.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using System.Text.Json;
using Xunit;

namespace fraud_poc_project.Tests.Controllers
{
    /// <summary>
    /// Unit tests for the login endpoint of FraudController. The existing FraudControllerTests cover
    /// the event queries; these cover the authentication branches.
    /// </summary>
    public class FraudControllerLoginTests
    {
        private readonly Mock<IJwtService> _mockJwtService;
        private readonly Mock<IMetricsService> _mockMetricsService;
        private readonly Mock<ILoginAttemptTracker> _mockLoginTracker;
        private readonly FraudController _controller;

        public FraudControllerLoginTests()
        {
            _mockJwtService = new Mock<IJwtService>();
            _mockMetricsService = new Mock<IMetricsService>();
            _mockLoginTracker = new Mock<ILoginAttemptTracker>();

            _controller = new FraudController(
                new Mock<IFraudRepository>().Object,
                _mockJwtService.Object,
                _mockMetricsService.Object,
                new Mock<ILogger<FraudController>>().Object,
                _mockLoginTracker.Object)
            {
                // Login writes the Retry-After header, so the controller needs an HttpContext.
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };
        }

        private static LoginRequest Request(string username, string password) =>
            new() { Username = username, Password = password };

        [Fact]
        public void Login_WithMissingCredentials_Returns400AndRecordsFailure()
        {
            var result = _controller.Login(Request(string.Empty, "secret"));

            _ = result.Should().BeOfType<BadRequestObjectResult>();
            _mockMetricsService.Verify(m => m.RecordAuthenticationAttempt(false), Times.Once);
            _mockJwtService.Verify(j => j.GenerateToken(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public void Login_WhenAccountIsLockedOut_Returns429WithRetryAfter()
        {
            var lockedUntil = DateTimeOffset.UtcNow.AddMinutes(2);
            _mockLoginTracker
                .Setup(t => t.IsLockedOut("fraud-analyst", out lockedUntil))
                .Returns(true);

            var result = _controller.Login(Request("fraud-analyst", "secret"));

            _ = result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(429);
            int.Parse(_controller.Response.Headers["Retry-After"].ToString()).Should().BeGreaterThan(60);
            _mockMetricsService.Verify(m => m.RecordAuthenticationAttempt(false), Times.Once);
            _mockJwtService.Verify(j => j.GenerateToken(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public void Login_WithValidCredentials_ReturnsTokenAndRecordsSuccess()
        {
            var validFrom = new DateTime(2026, 12, 10, 9, 0, 0);
            var validTo = validFrom.AddMinutes(60);
            DateTimeOffset notLocked = default;
            _mockLoginTracker.Setup(t => t.IsLockedOut("fraud-analyst", out notLocked)).Returns(false);
            _mockJwtService
                .Setup(j => j.GenerateToken("fraud-analyst", "SecurePass123!"))
                .Returns(("jwt-token-value", validFrom, validTo));
            _mockJwtService.SetupGet(j => j.ExpirationMinutes).Returns(60);

            var result = _controller.Login(Request("fraud-analyst", "SecurePass123!"));

            var ok = result.Should().BeOfType<OkObjectResult>().Subject;
            var json = JsonSerializer.SerializeToElement(ok.Value);
            json.GetProperty("token").GetString().Should().Be("jwt-token-value");
            json.GetProperty("expiresIn").GetString().Should().Be("60 minutes");
            json.GetProperty("tokenType").GetString().Should().Be("Bearer");
            _mockLoginTracker.Verify(t => t.RecordSuccess("fraud-analyst"), Times.Once);
            _mockMetricsService.Verify(m => m.RecordAuthenticationAttempt(true), Times.Once);
        }

        [Fact]
        public void Login_WithInvalidCredentials_Returns401AndRecordsFailure()
        {
            DateTimeOffset notLocked = default;
            _mockLoginTracker.Setup(t => t.IsLockedOut("fraud-analyst", out notLocked)).Returns(false);
            _mockJwtService
                .Setup(j => j.GenerateToken("fraud-analyst", "wrong"))
                .Returns((ValueTuple<string, DateTime, DateTime>?)null);

            var result = _controller.Login(Request("fraud-analyst", "wrong"));

            _ = result.Should().BeOfType<UnauthorizedObjectResult>();
            _mockLoginTracker.Verify(t => t.RecordFailure("fraud-analyst"), Times.Once);
            _mockMetricsService.Verify(m => m.RecordAuthenticationAttempt(false), Times.Once);
        }

        [Fact]
        public void Login_WhenAuthenticationExceptionIsThrown_Returns401WithDetail()
        {
            DateTimeOffset notLocked = default;
            _mockLoginTracker.Setup(t => t.IsLockedOut("fraud-analyst", out notLocked)).Returns(false);
            _mockJwtService
                .Setup(j => j.GenerateToken(It.IsAny<string>(), It.IsAny<string>()))
                .Throws(new AuthenticationException("signing key unavailable"));

            var result = _controller.Login(Request("fraud-analyst", "secret"));

            var unauthorized = result.Should().BeOfType<UnauthorizedObjectResult>().Subject;
            JsonSerializer.SerializeToElement(unauthorized.Value).GetProperty("detail").GetString()
                .Should().Be("signing key unavailable");
            _mockMetricsService.Verify(m => m.RecordAuthenticationAttempt(false), Times.Once);
        }

        [Fact]
        public void Login_WhenUnexpectedExceptionIsThrown_Returns500()
        {
            DateTimeOffset notLocked = default;
            _mockLoginTracker.Setup(t => t.IsLockedOut("fraud-analyst", out notLocked)).Returns(false);
            _mockJwtService
                .Setup(j => j.GenerateToken(It.IsAny<string>(), It.IsAny<string>()))
                .Throws(new InvalidOperationException("unexpected"));

            var result = _controller.Login(Request("fraud-analyst", "secret"));

            _ = result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(500);
        }
    }
}
