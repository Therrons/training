using FluentAssertions;
using fraud_poc_project.Services;
using Xunit;

namespace fraud_poc_project.Tests.Models
{
    /// <summary>
    /// Formatting and derived values for metric snapshots, including the zero-count cases.
    /// </summary>
    public class MetricsSnapshotFormattingTests
    {
        [Fact]
        public void ToString_WithNoEntries_ShowsNoDataForEverySection()
        {
            var text = new MetricsSnapshot().ToString();

            text.Should().Contain("FRAUD DETECTION METRICS");
            text.Split("(No data)").Length.Should().Be(4, "rule, database and Kafka sections each show no data");
        }

        [Fact]
        public void ToString_WithEntries_ListsEachOperationAndRule()
        {
            var snapshot = new MetricsSnapshot
            {
                RuleMetrics = new List<RuleMetrics>
                {
                    new() { RuleCode = "R001", ExecutionCount = 4, TriggeredCount = 1, TotalExecutionTime = 8 },
                    new() { RuleCode = "R002", ExecutionCount = 0, TriggeredCount = 0, TotalExecutionTime = 0 }
                },
                DatabaseOperationMetrics = new List<OperationMetrics>
                {
                    new() { OperationType = "Insert", Count = 2, TotalTime = 10 }
                },
                KafkaOperationMetrics = new List<OperationMetrics>
                {
                    new() { OperationType = "Produce", Count = 0, TotalTime = 0 }
                }
            };

            var text = snapshot.ToString();

            text.Should().Contain("R001:");
            text.Should().Contain("Executions: 4");
            text.Should().Contain("R002:");
            text.Should().Contain("Insert:");
            text.Should().Contain("Produce:");
        }

        [Fact]
        public void ToString_WithZeroCountDatabaseOperation_ShowsZeroAverageTime()
        {
            var snapshot = new MetricsSnapshot
            {
                DatabaseOperationMetrics = new List<OperationMetrics>
                {
                    new() { OperationType = "Select", Count = 0, TotalTime = 0 }
                }
            };

            var text = snapshot.ToString();

            text.Should().Contain("Select:");
            text.Should().Contain("Avg Time: 0ms");
        }

        [Fact]
        public void RuleMetrics_WithNoExecutions_ReportsZeroRatesAndTimes()
        {
            var rule = new RuleMetrics { RuleCode = "R003" };

            rule.TriggeredRate.Should().Be(0);
            rule.AvgExecutionTime.Should().Be(0);
        }

        [Fact]
        public void RuleMetrics_WithExecutions_ReportsRateAndAverage()
        {
            var rule = new RuleMetrics { RuleCode = "R004", ExecutionCount = 4, TriggeredCount = 1, TotalExecutionTime = 8 };

            rule.TriggeredRate.Should().Be(0.25m);
            rule.AvgExecutionTime.Should().Be(2);
        }

        [Fact]
        public void OperationMetrics_WithNoCount_ReportsZeroAverage()
        {
            new OperationMetrics { OperationType = "Insert" }.AvgTime.Should().Be(0);
        }

        [Fact]
        public void OperationMetrics_WithCount_ReportsAverage()
        {
            new OperationMetrics { OperationType = "Insert", Count = 2, TotalTime = 10 }.AvgTime.Should().Be(5);
        }
    }
}
