using FluentAssertions;
using fraud_poc_project.Exceptions;
using fraud_poc_project.Models;
using Xunit;

namespace fraud_poc_project.Tests.Models
{
    /// <summary>
    /// Covers small types that have no logic beyond their constructors and default values.
    /// </summary>
    public class SmallModelTests
    {
        [Fact]
        public void AuthenticationException_WithInnerException_PreservesIt()
        {
            var inner = new InvalidOperationException("signing key unavailable");

            var exception = new AuthenticationException("login failed", inner);

            exception.Message.Should().Be("login failed");
            exception.InnerException.Should().BeSameAs(inner);
        }

        [Fact]
        public void LoadSimulationResult_DefaultTopic_IsEmpty()
        {
            var result = new LoadSimulationResult();

            result.Topic.Should().BeEmpty();
            result.Requested.Should().Be(0);
        }

        [Fact]
        public void LoadSimulationResult_ReportsValuesSetAtConstruction()
        {
            var result = new LoadSimulationResult
            {
                Requested = 100,
                Produced = 98,
                Failed = 2,
                Topic = "poc-fraud-dev"
            };

            result.Produced.Should().Be(98);
            result.Failed.Should().Be(2);
            result.Topic.Should().Be("poc-fraud-dev");
        }
    }
}
