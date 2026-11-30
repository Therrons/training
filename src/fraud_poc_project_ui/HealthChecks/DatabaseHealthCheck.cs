using fraud_poc_project_repo;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace fraud_poc_project.HealthChecks
{
    // Readiness check for the database. The app can only serve traffic when it can reach Postgres and the
    // tables it writes to exist, so a missing login_attempt table (a skipped migration) reports unhealthy
    // here instead of failing on the first login.
    /// <summary>Readiness check that confirms the database is reachable and that the tables the app needs exist.</summary>
    public class DatabaseHealthCheck : IHealthCheck
    {
        /// <summary>The name this health check is registered under.</summary>
        public const string Name = "database";

        private static readonly string[] RequiredTables = { "fraud_event", "login_attempt" };

        private readonly string? _connectionString;
        private readonly string _schema;

        /// <summary>Reads the PostgreSQL connection string and database schema from configuration.</summary>
        public DatabaseHealthCheck(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("PostgreSQL");
            _schema = SchemaName.Validate(configuration["Database:DBSchema"] ?? "fr");
        }

        /// <summary>Returns healthy when the database is reachable and the required tables exist; otherwise returns unhealthy without exposing the exception.</summary>
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(_connectionString))
                return HealthCheckResult.Unhealthy("Database connection string is not configured.");

            try
            {
                await using var conn = new NpgsqlConnection(_connectionString);
                await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

                // Returns the table names that exist; a missing table is simply absent from the result
                await using var cmd = new NpgsqlCommand(
                    "SELECT t FROM unnest(@tables) AS t WHERE to_regclass(format('%I.%I', @schema, t)) IS NULL", conn);
                cmd.Parameters.AddWithValue("tables", RequiredTables);
                cmd.Parameters.AddWithValue("schema", _schema);

                await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                var missing = new System.Collections.Generic.List<string>();
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    missing.Add(reader.GetString(0));

                return missing.Count == 0
                    ? HealthCheckResult.Healthy("Database reachable and required tables present.")
                    : HealthCheckResult.Unhealthy($"Required tables are missing: {string.Join(", ", missing)}. Apply the database scripts.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                // The exception is not returned: health responses can reach callers outside the cluster
                return HealthCheckResult.Unhealthy("Database is not reachable.");
            }
        }
    }
}
