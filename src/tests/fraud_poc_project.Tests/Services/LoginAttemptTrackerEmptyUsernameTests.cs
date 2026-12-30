using FluentAssertions;
using fraud_poc_project.Services;
using Microsoft.Extensions.Options;
using Xunit;

namespace fraud_poc_project.Tests.Services
{
    /// <summary>
    /// A failure recorded without a username must be ignored, so it cannot lock out an empty account name.
    /// </summary>
    public class LoginAttemptTrackerEmptyUsernameTests
    {
        private static LoginAttemptTracker Create()
        {
            var options = Options.Create(new LoginSecuritySettings
            {
                MaxFailedAttempts = 1,
                FailureWindowMinutes = 15,
                LockoutMinutes = 15
            });

            return new LoginAttemptTracker(options);
        }

        [Theory]
        [InlineData("")]
        [InlineData(null)]
        public void RecordFailure_WithEmptyUsername_IsIgnored(string? username)
        {
            var tracker = Create();

            var act = () => tracker.RecordFailure(username!);

            act.Should().NotThrow();
            tracker.IsLockedOut(username ?? string.Empty, out _).Should().BeFalse();
        }
    }
}
