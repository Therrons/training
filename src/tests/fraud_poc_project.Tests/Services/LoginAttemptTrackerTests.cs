using FluentAssertions;
using fraud_poc_project.Services;
using fraud_poc_project_buss.Interfaces;
using fraud_poc_project_buss.Models;
using Microsoft.Extensions.Options;
using Xunit;

namespace fraud_poc_project.Tests.Services
{
    // Tests the tracker against an in-memory store, so the lockout behaviour is checked without a database.
    // The clock is injected, so window and lockout expiry are deterministic.
    public class LoginAttemptTrackerTests
    {
        private static readonly DateTimeOffset Start = new(2026, 10, 22, 8, 0, 0, TimeSpan.Zero);

        private sealed class FakeClock
        {
            public DateTimeOffset Now { get; set; } = Start;
        }

        private sealed class InMemoryStore : ILoginAttemptStore
        {
            public Dictionary<string, LoginAttemptState> States { get; } = new();

            public Task<LoginAttemptState?> GetAsync(string key, CancellationToken cancellationToken = default)
            {
                LoginAttemptState? state = States.TryGetValue(key, out var found) ? found : null;
                return Task.FromResult(state);
            }

            public Task<LoginAttemptState> RecordFailureAsync(string key, DateTimeOffset now, LoginAttemptPolicy policy,
                CancellationToken cancellationToken = default)
            {
                States.TryGetValue(key, out var current);
                var next = LoginAttemptRules.ApplyFailure(current, now, policy);
                States[key] = next;
                return Task.FromResult(next);
            }

            public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
            {
                States.Remove(key);
                return Task.CompletedTask;
            }
        }

        private static (LoginAttemptTracker tracker, FakeClock clock) Create()
        {
            var clock = new FakeClock();
            var options = Options.Create(new LoginSecuritySettings
            {
                MaxFailedAttempts = 3,
                FailureWindowMinutes = 10,
                LockoutMinutes = 5
            });

            return (new LoginAttemptTracker(new InMemoryStore(), options, () => clock.Now), clock);
        }

        [Fact]
        public async Task LockedUntil_NoFailures_ReturnsNull()
        {
            var (tracker, _) = Create();

            (await tracker.LockedUntilAsync("alice")).Should().BeNull();
        }

        [Fact]
        public async Task RecordFailure_BelowThreshold_DoesNotLock()
        {
            var (tracker, _) = Create();

            await tracker.RecordFailureAsync("alice");
            await tracker.RecordFailureAsync("alice");

            (await tracker.LockedUntilAsync("alice")).Should().BeNull();
        }

        [Fact]
        public async Task RecordFailure_ReachesThreshold_LocksAccountForTheLockoutDuration()
        {
            var (tracker, clock) = Create();

            await tracker.RecordFailureAsync("alice");
            await tracker.RecordFailureAsync("alice");
            await tracker.RecordFailureAsync("alice");

            (await tracker.LockedUntilAsync("alice")).Should().Be(clock.Now.AddMinutes(5));
        }

        [Fact]
        public async Task RecordSuccess_ClearsFailureHistory()
        {
            var (tracker, _) = Create();

            await tracker.RecordFailureAsync("alice");
            await tracker.RecordFailureAsync("alice");
            await tracker.RecordSuccessAsync("alice");
            await tracker.RecordFailureAsync("alice");
            await tracker.RecordFailureAsync("alice");

            (await tracker.LockedUntilAsync("alice")).Should().BeNull();
        }

        [Fact]
        public async Task RecordFailure_OutsideWindow_DoesNotAccumulate()
        {
            var (tracker, clock) = Create();

            await tracker.RecordFailureAsync("alice");
            await tracker.RecordFailureAsync("alice");
            clock.Now = clock.Now.AddMinutes(11);
            await tracker.RecordFailureAsync("alice");

            (await tracker.LockedUntilAsync("alice")).Should().BeNull();
        }

        [Fact]
        public async Task LockedUntil_AfterLockoutDuration_ReturnsNull()
        {
            var (tracker, clock) = Create();
            await tracker.RecordFailureAsync("alice");
            await tracker.RecordFailureAsync("alice");
            await tracker.RecordFailureAsync("alice");

            clock.Now = clock.Now.AddMinutes(6);

            (await tracker.LockedUntilAsync("alice")).Should().BeNull();
        }

        [Fact]
        public async Task Keys_AreCaseInsensitive()
        {
            var (tracker, _) = Create();

            await tracker.RecordFailureAsync("Alice");
            await tracker.RecordFailureAsync("ALICE");
            await tracker.RecordFailureAsync("alice");

            (await tracker.LockedUntilAsync("aLiCe")).Should().NotBeNull();
        }

        [Fact]
        public async Task OtherKeys_AreNotAffected()
        {
            var (tracker, _) = Create();
            await tracker.RecordFailureAsync("alice");
            await tracker.RecordFailureAsync("alice");
            await tracker.RecordFailureAsync("alice");

            (await tracker.LockedUntilAsync("bob")).Should().BeNull();
        }

        [Fact]
        public async Task EmptyKey_IsIgnored()
        {
            var (tracker, _) = Create();

            await tracker.RecordFailureAsync(string.Empty);
            await tracker.RecordSuccessAsync(string.Empty);

            (await tracker.LockedUntilAsync(string.Empty)).Should().BeNull();
        }
    }
}
