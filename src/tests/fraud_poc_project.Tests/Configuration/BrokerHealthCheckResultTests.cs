using FluentAssertions;
using fraud_poc_project.Configuration;
using Xunit;

namespace fraud_poc_project.Tests.Configuration
{
    /// <summary>
    /// Checks the default values of the broker health-check result.
    /// </summary>
    public class BrokerHealthCheckResultTests
    {
        [Fact]
        public void NewResult_DefaultsToUnhealthyWithEmptyMessage()
        {
            var result = new BrokerHealthCheckResult();

            result.IsHealthy.Should().BeFalse();
            result.IdempotenceEnabled.Should().BeFalse();
            result.Message.Should().BeEmpty();
        }
    }
}
