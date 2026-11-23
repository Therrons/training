using FluentAssertions;
using fraud_poc_project.HealthChecks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace fraud_poc_project.Tests.HealthChecks
{
    public class DatabaseHealthCheckTests
    {
        private static DatabaseHealthCheck Create(string? connectionString, string schema = "fr")
        {
            var values = new Dictionary<string, string?>
            {
                ["ConnectionStrings:PostgreSQL"] = connectionString,
                ["Database:DBSchema"] = schema
            };
            return new DatabaseHealthCheck(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        }

        [Fact]
        public async Task NoConnectionString_IsUnhealthy()
        {
            var result = await Create(connectionString: null).CheckHealthAsync(new HealthCheckContext());

            result.Status.Should().Be(HealthStatus.Unhealthy);
            result.Description.Should().Contain("connection string is not configured");
        }

        [Fact]
        public async Task UnreachableDatabase_IsUnhealthyWithoutLeakingTheException()
        {
            // Port 1 on localhost refuses the connection straight away
            const string unreachable = "Host=127.0.0.1;Port=1;Database=fraud_db;Username=u;Password=p;Timeout=2";

            var result = await Create(unreachable).CheckHealthAsync(new HealthCheckContext());

            result.Status.Should().Be(HealthStatus.Unhealthy);
            result.Description.Should().Be("Database is not reachable.");
            result.Exception.Should().BeNull("the exception text must not be returned to callers");
        }

        [Fact]
        public void InvalidSchema_IsRejectedAtConstruction()
        {
            var act = () => Create("Host=localhost", schema: "fr; drop table x");

            act.Should().Throw<InvalidOperationException>();
        }
    }
}
