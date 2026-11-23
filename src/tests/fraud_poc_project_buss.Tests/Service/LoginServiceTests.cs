using FluentAssertions;
using fraud_poc_project_buss.Dto;
using fraud_poc_project_buss.Interfaces;
using fraud_poc_project_buss.Service;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace fraud_poc_project_buss.Tests.Service
{
    public class LoginServiceTests
    {
        private readonly Mock<IJwtService> _jwt = new();
        private readonly Mock<ILoginAttemptTracker> _tracker = new();
        private readonly Mock<IAuthenticationMetrics> _metrics = new();

        private const string Client = "10.0.0.1";
        private const string AttemptKey = "user|10.0.0.1";

        private LoginService CreateService() =>
            new(_jwt.Object, _tracker.Object, _metrics.Object, NullLogger<LoginService>.Instance);

        public LoginServiceTests()
        {
            // By default nothing is locked and every call completes
            _tracker.Setup(t => t.LockedUntilAsync(It.IsAny<string>())).ReturnsAsync((DateTimeOffset?)null);
            _tracker.Setup(t => t.RecordFailureAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
            _tracker.Setup(t => t.RecordSuccessAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
        }

        [Fact]
        public async Task LoginAsync_WithMissingPassword_ReturnsMissingCredentialsAndRecordsFailure()
        {
            var result = await CreateService().LoginAsync("user", " ", Client);

            result.Outcome.Should().Be(LoginOutcome.MissingCredentials);
            _metrics.Verify(m => m.RecordAuthenticationAttempt(false), Times.Once);
            _jwt.Verify(j => j.GenerateToken(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task LoginAsync_WhenLockedOut_ReturnsLockedOutWithAtLeastSixtySecondsRetry()
        {
            _tracker.Setup(t => t.LockedUntilAsync(AttemptKey))
                .ReturnsAsync(DateTimeOffset.UtcNow.AddSeconds(10));

            var result = await CreateService().LoginAsync("user", "pw", Client);

            result.Outcome.Should().Be(LoginOutcome.LockedOut);
            result.RetryAfterSeconds.Should().Be(60, "the minimum retry wait is 60 seconds");
            _jwt.Verify(j => j.GenerateToken(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task LoginAsync_FromAnotherClient_IsNotBlockedByLockoutForThisClient()
        {
            // The lock is stored against the locked client's key only
            _tracker.Setup(t => t.LockedUntilAsync(AttemptKey))
                .ReturnsAsync(DateTimeOffset.UtcNow.AddMinutes(5));
            _jwt.Setup(j => j.GenerateToken("user", "pw"))
                .Returns(("token-value", DateTime.UtcNow, DateTime.UtcNow.AddMinutes(60)));

            var result = await CreateService().LoginAsync("user", "pw", "10.0.0.2");

            result.Outcome.Should().Be(LoginOutcome.Succeeded);
        }

        [Fact]
        public async Task LoginAsync_WithWrongCredentials_RecordsFailureAndReturnsInvalidCredentials()
        {
            _jwt.Setup(j => j.GenerateToken("user", "wrong")).Returns((ValueTuple<string, DateTime, DateTime>?)null);

            var result = await CreateService().LoginAsync("user", "wrong", Client);

            result.Outcome.Should().Be(LoginOutcome.InvalidCredentials);
            _tracker.Verify(t => t.RecordFailureAsync(AttemptKey), Times.Once);
            _tracker.Verify(t => t.RecordSuccessAsync(It.IsAny<string>()), Times.Never);
            _metrics.Verify(m => m.RecordAuthenticationAttempt(false), Times.Once);
        }

        [Fact]
        public async Task LoginAsync_WithValidCredentials_ReturnsTokenAndRecordsSuccess()
        {
            var validFrom = new DateTime(2026, 11, 18, 10, 0, 0);
            var validTo = validFrom.AddMinutes(60);
            _jwt.Setup(j => j.GenerateToken("user", "pw"))
                .Returns(("token-value", validFrom, validTo));
            _jwt.SetupGet(j => j.ExpirationMinutes).Returns(60);

            var result = await CreateService().LoginAsync("user", "pw", Client);

            result.Outcome.Should().Be(LoginOutcome.Succeeded);
            result.Token.Should().Be("token-value");
            result.ValidFrom.Should().Be(validFrom);
            result.ValidTo.Should().Be(validTo);
            result.ExpirationMinutes.Should().Be(60);
            _tracker.Verify(t => t.RecordSuccessAsync(AttemptKey), Times.Once);
            _metrics.Verify(m => m.RecordAuthenticationAttempt(true), Times.Once);
        }
    }
}
