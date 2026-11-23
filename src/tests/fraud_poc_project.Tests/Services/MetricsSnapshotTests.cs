using FluentAssertions;
using fraud_poc_project.Services;
using Xunit;

namespace fraud_poc_project.Tests.Services
{
    public class MetricsSnapshotTests
    {
        [Fact]
        public void ToString_WithRuleDatabaseAndKafkaData_ListsEachOperation()
        {
            var snapshot = new MetricsSnapshot
            {
                Timestamp = DateTime.UtcNow,
                RuleMetrics = new List<RuleMetrics>
                {
                    new() { RuleCode = "HIGH_AMOUNT", ExecutionCount = 4, TriggeredCount = 1, TotalExecutionTime = 8 }
                },
                DatabaseOperationMetrics = new List<OperationMetrics>
                {
                    new() { OperationType = "SaveFraudEvent", Count = 2, TotalTime = 30 }
                },
                KafkaOperationMetrics = new List<OperationMetrics>
                {
                    new() { OperationType = "Consume", Count = 3, TotalTime = 9 }
                }
            };

            var text = snapshot.ToString();

            text.Should().Contain("HIGH_AMOUNT:");
            text.Should().Contain("Executions: 4");
            text.Should().Contain("Triggered: 1 (");
            text.Should().Contain("Avg Time: 2ms");
            text.Should().Contain("SaveFraudEvent:");
            text.Should().Contain("Avg Time: 15ms");
            text.Should().Contain("Consume:");
            text.Should().Contain("Avg Time: 3ms");
        }

        [Fact]
        public void ToString_WithNoOperations_ShowsNoData()
        {
            var text = new MetricsSnapshot { Timestamp = DateTime.UtcNow }.ToString();

            text.Should().Contain("(No data)");
        }

        [Fact]
        public void RuleMetrics_RatesAreZeroWhenNothingExecuted()
        {
            var rule = new RuleMetrics { RuleCode = "VELOCITY" };

            rule.TriggeredRate.Should().Be(0m);
            rule.AvgExecutionTime.Should().Be(0);
        }

        [Fact]
        public void RuleMetrics_RatesAreCalculatedFromCounts()
        {
            var rule = new RuleMetrics { RuleCode = "VELOCITY", ExecutionCount = 4, TriggeredCount = 1, TotalExecutionTime = 20 };

            rule.TriggeredRate.Should().Be(0.25m);
            rule.AvgExecutionTime.Should().Be(5);
        }

        [Fact]
        public void OperationMetrics_AverageIsZeroWhenNoCalls()
        {
            new OperationMetrics { OperationType = "Consume" }.AvgTime.Should().Be(0);
        }

        [Fact]
        public void OperationMetrics_AverageIsTotalTimeOverCount()
        {
            new OperationMetrics { OperationType = "Consume", Count = 4, TotalTime = 10 }.AvgTime.Should().Be(2);
        }

        [Fact]
        public void ToString_IncludesTheHeadingsAndTheTimestamp()
        {
            var snapshot = new MetricsSnapshot { Timestamp = new DateTime(2026, 11, 19, 12, 0, 0) };

            var text = snapshot.ToString();

            text.Should().Contain("FRAUD DETECTION METRICS");
            text.Should().Contain("Timestamp: 2026-11-19 12:00:00");
            text.Should().Contain("TRANSACTION METRICS:");
            text.Should().Contain("PROCESSING TIME (ms):");
        }

        [Fact]
        public void ToString_IncludesTheProcessingTimesInMilliseconds()
        {
            var snapshot = new MetricsSnapshot
            {
                Timestamp = DateTime.UtcNow,
                MinProcessingTime = 5,
                MaxProcessingTime = 90,
                P95ProcessingTime = 70,
                P99ProcessingTime = 85
            };

            var text = snapshot.ToString();

            text.Should().Contain("5ms");
            text.Should().Contain("90ms");
            text.Should().Contain("70ms");
            text.Should().Contain("85ms");
        }
    }
}
