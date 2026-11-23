using fraud_poc_project.Interfaces;
using fraud_poc_project_buss.Helper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Linq;

namespace fraud_poc_project.Services
{
    public class AuthenticationService : IAuthenticationService
    {
        private readonly string _validUsername;
        private readonly string _validPassword;
        private readonly bool _allowConfiguredFallback;
        private readonly ReferenceDataCache _referenceData;
        private readonly ILogger<AuthenticationService> _logger;

        public AuthenticationService(
            IConfiguration configuration,
            IOptions<LoginSecuritySettings> securitySettings,
            ReferenceDataCache referenceData,
            ILogger<AuthenticationService> logger)
        {
            _logger = logger;
            _referenceData = referenceData;
            _allowConfiguredFallback = securitySettings.Value.AllowConfiguredCredentialFallback;

            // The configured pair is only read when it is allowed to be used
            if (_allowConfiguredFallback)
            {
                _validUsername = configuration["API_USERNAME"]
                    ?? throw new InvalidOperationException("API_USERNAME not configured");
                _validPassword = configuration["API_PASSWORD"]
                    ?? throw new InvalidOperationException("API_PASSWORD not configured");
            }
            else
            {
                _validUsername = string.Empty;
                _validPassword = string.Empty;
            }

            _logger.LogInformationOnly("AuthenticationService initialized");
        }

        public bool ValidateCredentials(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                _logger.LogWarning("Credential validation failed: empty username or password");
                return false;
            }

            if (_referenceData.LoginsLoadedFromDatabase)
            {
                return ValidateAgainstDatabase(username, password);
            }

            if (!_allowConfiguredFallback)
            {
                _logger.LogError("Credential validation failed: database logins are unavailable and the configured fallback is disabled");
                return false;
            }

            // Only reached when the database logins are unavailable and the fallback is enabled
            _logger.LogWarning("Validating against configured credentials because database logins are unavailable");
            return ValidateAgainstConfiguration(username, password);
        }

        // The database is the source of truth once its logins have been loaded
        private bool ValidateAgainstDatabase(string username, string password)
        {
            var login = _referenceData.Logins
                .FirstOrDefault(l => string.Equals(l.UserserName, username, StringComparison.Ordinal));

            if (login == null)
            {
                return false;
            }

            // Stored passwords are PBKDF2 hashes; the comparison is constant-time
            return PasswordHasher.Verify(password, login.PassWord);
        }

        private bool ValidateAgainstConfiguration(string username, string password)
        {
            // Fixed-time comparison, so a response cannot reveal how much of the password matched
            bool usernameMatch = username.SensitiveDataCompare(_validUsername);
            bool passwordMatch = password.SensitiveDataCompare(_validPassword);

            return usernameMatch && passwordMatch;
        }
    }
}
