namespace fraud_poc_project_buss.Models
{
    // Lockout state for one login key (a username and client address pair).
    public sealed record LoginAttemptState(int Failures, DateTimeOffset WindowStart, DateTimeOffset? LockedUntil);

    // The thresholds the lockout rules are applied with.
    public sealed record LoginAttemptPolicy(int MaxFailedAttempts, TimeSpan FailureWindow, TimeSpan LockoutDuration);

    // Lockout rules kept free of storage, so every store applies exactly the same logic.
    public static class LoginAttemptRules
    {
        // Counts a failed login. A failure after the window has expired starts a new window.
        // Reaching the threshold locks the key and clears the count, so the next window starts fresh after the lock.
        public static LoginAttemptState ApplyFailure(LoginAttemptState? current, DateTimeOffset now, LoginAttemptPolicy policy)
        {
            var state = current ?? new LoginAttemptState(0, now, null);

            var windowExpired = now - state.WindowStart > policy.FailureWindow;
            var failures = (windowExpired ? 0 : state.Failures) + 1;

            if (failures >= policy.MaxFailedAttempts)
                return new LoginAttemptState(0, now, now + policy.LockoutDuration);

            return new LoginAttemptState(failures, windowExpired ? now : state.WindowStart, state.LockedUntil);
        }

        // Returns when the lock ends, or null when the key is not locked at this moment.
        public static DateTimeOffset? LockedUntil(LoginAttemptState? state, DateTimeOffset now) =>
            state?.LockedUntil is { } until && until > now ? until : null;
    }
}
