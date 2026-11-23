using fraud_poc_project_buss.Dto;
using fraud_poc_project_buss.Helper;
using fraud_poc_project_buss.Interfaces;
using Microsoft.Extensions.Logging;

namespace fraud_poc_project_buss.Service
{
    public class LoginService : ILoginService
    {
        // A locked-out client is told to wait at least a minute, so a short countdown does not invite constant retries.
        private const int MinimumRetryAfterSeconds = 60;

        private readonly IJwtService _jwtService;
        private readonly ILoginAttemptTracker _loginTracker;
        private readonly IAuthenticationMetrics _metrics;
        private readonly ILogger<LoginService> _logger;

        public LoginService(
            IJwtService jwtService,
            ILoginAttemptTracker loginTracker,
            IAuthenticationMetrics metrics,
            ILogger<LoginService> logger)
        {
            _jwtService = jwtService;
            _loginTracker = loginTracker;
            _metrics = metrics;
            _logger = logger;
        }

        // The lockout check runs before the password is verified, so a locked account cannot be probed
        // for its password while the lock is in place.
        public async Task<LoginResult> LoginAsync(string? username, string? password, string? clientAddress)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                _logger.LogWarning("Login attempt with missing credentials");
                _metrics.RecordAuthenticationAttempt(false);
                return new LoginResult { Outcome = LoginOutcome.MissingCredentials };
            }

            // Keyed on the client as well as the username, so one client cannot lock a user out for everyone else
            var attemptKey = $"{username}|{clientAddress ?? "unknown"}";

            var lockedUntil = await _loginTracker.LockedUntilAsync(attemptKey).ConfigureAwait(false);
            if (lockedUntil is { } until)
            {
                var secondsLeft = (int)Math.Ceiling((until - DateTimeOffset.UtcNow).TotalSeconds);
                _logger.LogWarning("Login blocked, account temporarily locked for username: {Username}", username);
                _metrics.RecordAuthenticationAttempt(false);
                return new LoginResult
                {
                    Outcome = LoginOutcome.LockedOut,
                    RetryAfterSeconds = Math.Max(MinimumRetryAfterSeconds, secondsLeft)
                };
            }

            var token = _jwtService.GenerateToken(username, password);
            if (token == null)
            {
                await _loginTracker.RecordFailureAsync(attemptKey).ConfigureAwait(false);
                _logger.LogWarning("Failed login attempt for username: {Username}", username);
                _metrics.RecordAuthenticationAttempt(false);
                return new LoginResult { Outcome = LoginOutcome.InvalidCredentials };
            }

            await _loginTracker.RecordSuccessAsync(attemptKey).ConfigureAwait(false);
            _logger.LogInformationOnly("Successful login for username: {Username}", username);
            _metrics.RecordAuthenticationAttempt(true);

            return new LoginResult
            {
                Outcome = LoginOutcome.Succeeded,
                Token = token.Value.token,
                ValidFrom = token.Value.validFrom,
                ValidTo = token.Value.validTo,
                ExpirationMinutes = _jwtService.ExpirationMinutes
            };
        }
    }
}
