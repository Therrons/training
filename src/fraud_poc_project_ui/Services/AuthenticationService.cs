using fraud_poc_project.Interfaces;
using fraud_poc_project_buss.Helper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;

namespace fraud_poc_project.Services
{
    /// <summary>
    /// Checks the API login against API_USERNAME and API_PASSWORD. In AWS these come from Secrets Manager
    /// (through deploy-https.ps1 or the ExternalSecret); locally they come from secrets.json.
    /// The database is not used for this check.
    /// </summary>
    public class AuthenticationService : IAuthenticationService
    {
        private readonly string _validUsername;
        private readonly string _validPassword;
        private readonly ILogger<AuthenticationService> _logger;

        /// <summary>
        /// Initialises the service and reads the configured API username and password.
        /// </summary>
        public AuthenticationService(IConfiguration configuration, ILogger<AuthenticationService> logger)
        {
            _logger = logger;

            // A missing pair stops the application at startup, rather than refusing every login later
            _validUsername = Required(configuration, "API_USERNAME");
            _validPassword = Required(configuration, "API_PASSWORD");

            _logger.LogInformationOnly("AuthenticationService initialized");
        }

        /// <summary>
        /// Checks the supplied username and password against the configured API credentials.
        /// </summary>
        public bool ValidateCredentials(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                _logger.LogWarning("Credential validation failed: empty username or password");
                return false;
            }

            // Fixed-time comparisons, so a response cannot reveal how much of either value matched.
            // Both comparisons always run, so the timing does not show which one failed.
            bool usernameMatch = username.SensitiveDataCompare(_validUsername);
            bool passwordMatch = password.SensitiveDataCompare(_validPassword);

            return usernameMatch && passwordMatch;
        }

        private static string Required(IConfiguration configuration, string key)
        {
            var value = configuration[key];
            if (string.IsNullOrWhiteSpace(value))
                throw new InvalidOperationException($"{key} not configured");

            return value;
        }
    }
}
