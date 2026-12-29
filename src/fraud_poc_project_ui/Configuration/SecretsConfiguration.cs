using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;

namespace fraud_poc_project.Configuration
{
    // When running locally (environment "loc"), loads secrets from a local secrets.json file
    // (git-ignored), so developers don't need a cluster just to run the app on their own machine.
    // In Kubernetes the values come from environment variables set by the chart.
    public static class SecretsConfiguration
    {
        public static void ConfigureSecrets(this WebApplicationBuilder builder)
        {
            var envName = builder.Environment.EnvironmentName.Trim().ToLower();

            if (envName == "loc")
                builder.Configuration.AddJsonFile("secrets.json", optional: true, reloadOnChange: true);

        }
    }
}
