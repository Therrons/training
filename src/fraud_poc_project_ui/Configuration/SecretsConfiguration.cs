using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;

namespace fraud_poc_project.Configuration
{
    /// <summary>
    /// When running locally, loads secrets from a local secrets.json file instead of AWS
    /// Secrets Manager, so developers don't need AWS access just to run the app on their
    /// own machine.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public static class SecretsConfiguration
    {
        /// <summary>
        /// Adds the local secrets.json file as a configuration source when running in the loc environment.
        /// </summary>
        public static void ConfigureSecrets(this WebApplicationBuilder builder)
        {
            var envName = builder.Environment.EnvironmentName.Trim().ToLower();

            if (envName == "loc")
                builder.Configuration.AddJsonFile("secrets.json", optional: true, reloadOnChange: true);

        }
    }
}
