using FluentAssertions;
using fraud_poc_project_buss.Models;
using Xunit;

namespace fraud_poc_project_buss.Tests.Service
{
    public class LoginAttemptRulesTests
    {
        private static readonly DateTimeOffset Now = new(2026, 11, 23, 9, 0, 0, TimeSpan.Zero);
        private static readonly LoginAttemptPolicy Policy =
            new(MaxFailedAttempts: 3, FailureWindow: TimeSpan.FromMinutes(10), LockoutDuration: TimeSpan.FromMinutes(5));

        [Fact]
        public void ApplyFailure_FirstFailure_StartsACountAtOne()
        {
            var state = LoginAttemptRules.ApplyFailure(null, Now, Policy);

            state.Should().Be(new LoginAttemptState(1, Now, null));
        }

        [Fact]
        public void ApplyFailure_ReachingTheThreshold_LocksAndResetsTheCount()
        {
            var state = LoginAttemptRules.ApplyFailure(new LoginAttemptState(2, Now, null), Now, Policy);

            state.Failures.Should().Be(0);
            state.LockedUntil.Should().Be(Now.AddMinutes(5));
        }

        [Fact]
        public void ApplyFailure_AfterTheWindowExpires_StartsAFreshWindow()
        {
            var earlier = Now.AddMinutes(-11);
            var state = LoginAttemptRules.ApplyFailure(new LoginAttemptState(2, earlier, null), Now, Policy);

            state.Should().Be(new LoginAttemptState(1, Now, null));
        }

        [Fact]
        public void ApplyFailure_InsideTheWindow_KeepsTheWindowStart()
        {
            var windowStart = Now.AddMinutes(-5);
            var state = LoginAttemptRules.ApplyFailure(new LoginAttemptState(1, windowStart, null), Now, Policy);

            state.Should().Be(new LoginAttemptState(2, windowStart, null));
        }

        [Fact]
        public void LockedUntil_WhileLocked_ReturnsTheEndOfTheLock()
        {
            var until = Now.AddMinutes(2);

            LoginAttemptRules.LockedUntil(new LoginAttemptState(0, Now, until), Now).Should().Be(until);
        }

        [Fact]
        public void LockedUntil_WhenTheLockHasEnded_ReturnsNull()
        {
            LoginAttemptRules.LockedUntil(new LoginAttemptState(0, Now, Now.AddMinutes(-1)), Now).Should().BeNull();
        }

        [Fact]
        public void LockedUntil_WithNoState_ReturnsNull()
        {
            LoginAttemptRules.LockedUntil(null, Now).Should().BeNull();
        }
    }
}
