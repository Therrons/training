using fraud_poc_project.Interfaces;
using fraud_poc_project_buss.Interfaces;
using fraud_poc_project_buss.Models;
using Microsoft.Extensions.Options;
using System;
using System.Threading.Tasks;

namespace fraud_poc_project.Services
{
    public class LoginSecuritySettings
    {
        public int MaxFailedAttempts { get; set; } = 5;

        public int FailureWindowMinutes { get; set; } = 15;

        public int LockoutMinutes { get; set; } = 15;

        // When true, the API_USERNAME/API_PASSWORD pair is accepted if the database logins cannot be loaded.
        // Off by default, so an outage cannot silently switch authentication to the configured pair.
        public bool AllowConfiguredCredentialFallback { get; set; } = false;
    }

    // Lockout state lives in the shared store, so a lock applied by one instance holds on every instance.
    // Keys are compared case-insensitively, so "Alice" and "alice" count as one account.
    public class LoginAttemptTracker : ILoginAttemptTracker
    {
        private readonly ILoginAttemptStore _store;
        private readonly LoginAttemptPolicy _policy;
        private readonly Func<DateTimeOffset> _clock;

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

        public async Task<DateTimeOffset?> LockedUntilAsync(string key)
        {
            if (string.IsNullOrEmpty(key))
                return null;

            var state = await _store.GetAsync(Normalise(key)).ConfigureAwait(false);
            return LoginAttemptRules.LockedUntil(state, _clock());
        }

        public async Task RecordFailureAsync(string key)
        {
            if (string.IsNullOrEmpty(key))
                return;

            await _store.RecordFailureAsync(Normalise(key), _clock(), _policy).ConfigureAwait(false);
        }

        public async Task RecordSuccessAsync(string key)
        {
            if (string.IsNullOrEmpty(key))
                return;

            await _store.DeleteAsync(Normalise(key)).ConfigureAwait(false);
        }

        private static string Normalise(string key) => key.ToLowerInvariant();
    }
}
