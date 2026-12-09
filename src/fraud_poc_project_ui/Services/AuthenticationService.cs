using fraud_poc_project.Interfaces;
using fraud_poc_project.Security;
using fraud_poc_project_buss.Helper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;

namespace fraud_poc_project.Services
{
    /// <summary>
    /// One API login. The policy comes from the number before ':' in API_USERNAME.
    /// </summary>
    public sealed record ApiCredential(AppPolicies Policy, string Username, string Password);

    /// <summary>
    /// Checks API logins against the credentials in API_USERNAME and API_PASSWORD.
    /// API_USERNAME is a comma-separated list of "policy:username" entries, for example
    /// "1:analyst,2:admin". API_PASSWORD is a comma-separated list with one password per entry,
    /// in the same order. Passwords must not contain commas.
    /// </summary>
    public class AuthenticationService : IAuthenticationService
    {
        private readonly IReadOnlyList<ApiCredential> _credentials;
        private readonly ILogger<AuthenticationService> _logger;

        public AuthenticationService(IConfiguration configuration, ILogger<AuthenticationService> logger)
        {
            _logger = logger;

            var usernames = configuration["API_USERNAME"]
                ?? throw new InvalidOperationException("API_USERNAME not configured");
            var passwords = configuration["API_PASSWORD"]
                ?? throw new InvalidOperationException("API_PASSWORD not configured");

            _credentials = ParseCredentials(usernames, passwords);

            _logger.LogInformationOnly("AuthenticationService initialized with {Count} API credential(s)", _credentials.Count);
        }

        /// <summary>
        /// Splits the two configuration values into credentials. Error messages never include the values.
        /// </summary>
        public static IReadOnlyList<ApiCredential> ParseCredentials(string usernames, string passwords)
        {
            var userEntries = usernames.Split(',');
            var passwordEntries = passwords.Split(',');

            if (userEntries.Length != passwordEntries.Length)
                throw new InvalidOperationException(
                    "API_USERNAME and API_PASSWORD must contain the same number of comma-separated entries.");

            var credentials = new List<ApiCredential>(userEntries.Length);

            for (int i = 0; i < userEntries.Length; i++)
            {
                var entry = userEntries[i];
                int separator = entry.IndexOf(':');

                if (separator <= 0)
                    throw new InvalidOperationException(
                        $"API_USERNAME entry {i + 1} must be in the form <policy number>:<username>.");

                if (!int.TryParse(entry.AsSpan(0, separator), out int policyNumber)
                    || !Enum.IsDefined(typeof(AppPolicies), policyNumber))
                    throw new InvalidOperationException(
                        $"API_USERNAME entry {i + 1} has an unknown policy number.");

                var username = entry.Substring(separator + 1);
                var password = passwordEntries[i];

                if (username.Length == 0 || password.Length == 0)
                    throw new InvalidOperationException(
                        $"API_USERNAME and API_PASSWORD entry {i + 1} must not be empty.");

                credentials.Add(new ApiCredential((AppPolicies)policyNumber, username, password));
            }

            return credentials;
        }

        /// <summary>
        /// Returns the policy of the matching credential, or null when no credential matches.
        /// </summary>
        public AppPolicies? Authenticate(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                _logger.LogWarning("Credential validation failed: empty username or password");
                return null;
            }

            AppPolicies? matchedPolicy = null;

            // Compare every entry, without stopping at the first match, so timing does not show which entry matched.
            foreach (var credential in _credentials)
            {
                bool usernameMatch = username.SensitiveDataCompare(credential.Username);
                bool passwordMatch = password.SensitiveDataCompare(credential.Password);

                if (usernameMatch && passwordMatch)
                    matchedPolicy ??= credential.Policy;
            }

            if (matchedPolicy is null)
            {
                _logger.LogWarning($"Failed authentication attempt for username: {username}");
            }

            return matchedPolicy;
        }
    }
}
