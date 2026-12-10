using FluentAssertions;
using fraud_poc_project.Services;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace fraud_poc_project.Tests.Services
{
    /// <summary>
    /// Checks that metric counts stay correct after the timing lists are trimmed to their retention limit (500 entries).
    /// </summary>
    public class MetricsServiceRetentionTests
    {
        private const int Recorded = 600;

        private static MetricsService Create() =>
            new(new Mock<ILogger<MetricsService>>().Object);

        [Fact]
        public void RecordRuleExecution_BeyondRetentionLimit_KeepsFullExecutionCount()
        {
            var service = Create();

            for (var i = 0; i < Recorded; i++)
                service.RecordRuleExecution("R001", triggered: i % 2 == 0, elapsedMilliseconds: 1);

            var rule = service.GetSnapshot().RuleMetrics.Single(r => r.RuleCode == "R001");
            rule.ExecutionCount.Should().Be(Recorded);
            rule.TriggeredCount.Should().Be(Recorded / 2);
        }

        [Fact]
        public void RecordDatabaseOperation_BeyondRetentionLimit_KeepsFullCount()
        {
            var service = Create();

            for (var i = 0; i < Recorded; i++)
                service.RecordDatabaseOperation("Insert", elapsedMilliseconds: 2);

            var operation = service.GetSnapshot().DatabaseOperationMetrics.Single(o => o.OperationType == "Insert");
            operation.Count.Should().Be(Recorded);
            operation.TotalTime.Should().Be(Recorded * 2);
        }

        [Fact]
        public void RecordKafkaEvent_BeyondRetentionLimit_KeepsFullCount()
        {
            var service = Create();

            for (var i = 0; i < Recorded; i++)
                service.RecordKafkaEvent("Produce", elapsedMilliseconds: 3);

            var operation = service.GetSnapshot().KafkaOperationMetrics.Single(o => o.OperationType == "Produce");
            operation.Count.Should().Be(Recorded);
            operation.TotalTime.Should().Be(Recorded * 3);
        }
    }
}
