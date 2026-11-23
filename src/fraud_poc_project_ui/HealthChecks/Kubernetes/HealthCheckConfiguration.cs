using fraud_poc_project.HealthChecks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using System.Linq;

namespace HealthChecks.Kubernetes
{
    public static class HealthCheckConfiguration
    {
        // the below hooks up to the values.yaml in the HELM chart under 'livenessProbe | readinessProbe'

        // Readiness tag: checks registered with this tag decide whether the pod receives traffic.
        public const string ReadyTag = "ready";

        public static IServiceCollection AddFraudHealthChecks(this IServiceCollection services)
        {
            services.AddHealthChecks()
                .AddCheck<DatabaseHealthCheck>(DatabaseHealthCheck.Name, tags: new[] { ReadyTag });

            return services;
        }

        public static WebApplication ConfigureHealthChecks(this WebApplication app)
        {
            // The process is running. This never calls the database, so a slow or down database
            // does not make Kubernetes restart the pod.
            app.MapHealthChecks("/health/liveness", new HealthCheckOptions
            {
                Predicate = _ => false
            });

            // The app can serve traffic: the database is reachable and its tables exist.
            app.MapHealthChecks("/health/readiness", new HealthCheckOptions
            {
                Predicate = registration => registration.Tags.Contains(ReadyTag)
            });

            return app;
        }
    }
}
