using fraud_poc_project.Interfaces;
using fraud_poc_project_buss.Interfaces;
using fraud_poc_project_buss.Models;
using Microsoft.Extensions.Options;
using System;
using System.Threading.Tasks;

namespace fraud_poc_project.Services
{
    /// <summary>
    /// Settings that control how many failed logins are allowed and how long a lockout lasts.
    /// </summary>
    public class LoginSecuritySettings
    {
        /// <summary>
        /// Number of failed attempts allowed within the failure window before a lockout.
        /// </summary>
        public int MaxFailedAttempts { get; set; } = 5;

        /// <summary>
        /// Length of the window, in minutes, in which failed attempts are counted.
        /// </summary>
        public int FailureWindowMinutes { get; set; } = 15;

        /// <summary>
        /// Length of the lockout, in minutes, applied after too many failures.
        /// </summary>
        public int LockoutMinutes { get; set; } = 15;

    }

    /// <summary>
    /// Lockout state lives in the shared store, so a lock applied by one instance holds on every instance.
    /// Keys are compared case-insensitively, so "Alice" and "alice" count as one account.
    /// </summary>
    public class LoginAttemptTracker : ILoginAttemptTracker
    {
        private readonly ILoginAttemptStore _store;
        private readonly LoginAttemptPolicy _policy;
        private readonly Func<DateTimeOffset> _clock;

        /// <summary>
        /// Initialises the tracker with its backing store, settings and optional clock.
        /// </summary>
        public LoginAttemptTracker(ILoginAttemptStore store, IOptions<LoginSecuritySettings> options, Func<DateTimeOffset>? clock = null)
        {
            _store = store;
            _clock = clock ?? (() => DateTimeOffset.UtcNow);

            var settings = options.Value;
            _policy = new LoginAttemptPolicy(
                Math.Max(1, settings.MaxFailedAttempts),
                TimeSpan.FromMinutes(Math.Max(1, settings.FailureWindowMinutes)),
                TimeSpan.FromMinutes(Math.Max(1, settings.LockoutMinutes)));
        }

        /// <summary>
        /// Returns when the key is locked until, or null if it is not locked.
        /// </summary>
        public async Task<DateTimeOffset?> LockedUntilAsync(string key)
        {
            if (string.IsNullOrEmpty(key))
                return null;

            var state = await _store.GetAsync(Normalise(key)).ConfigureAwait(false);
            return LoginAttemptRules.LockedUntil(state, _clock());
        }

        /// <summary>
        /// Records a failed login attempt for the key.
        /// </summary>
        public async Task RecordFailureAsync(string key)
        {
            if (string.IsNullOrEmpty(key))
                return;

            await _store.RecordFailureAsync(Normalise(key), _clock(), _policy).ConfigureAwait(false);
        }

        /// <summary>
        /// Clears the failed login state for the key after a successful login.
        /// </summary>
        public async Task RecordSuccessAsync(string key)
        {
            if (string.IsNullOrEmpty(key))
                return;

            await _store.DeleteAsync(Normalise(key)).ConfigureAwait(false);
        }

        private static string Normalise(string key) => key.ToLowerInvariant();
    }
}
