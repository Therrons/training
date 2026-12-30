using FluentAssertions;
using fraud_poc_project.Controllers;
using fraud_poc_project.Interfaces;
using fraud_poc_project.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using System.Text.Json;
using Xunit;

namespace fraud_poc_project.Tests.Controllers
{
    /// <summary>
    /// Unit tests for MetricsController. The metrics service is mocked, so each test checks only
    /// how the controller maps a snapshot to its response and how it handles failures.
    /// </summary>
    public class MetricsControllerTests
    {
        private readonly Mock<IMetricsService> _mockMetricsService;
        private readonly Mock<ILogger<MetricsController>> _mockLogger;
        private readonly MetricsController _controller;

        public MetricsControllerTests()
        {
            _mockMetricsService = new Mock<IMetricsService>();
            _mockLogger = new Mock<ILogger<MetricsController>>();
            _controller = new MetricsController(_mockMetricsService.Object, _mockLogger.Object);
        }

        private static MetricsSnapshot BuildSnapshot() => new()
        {
            Timestamp = new DateTime(2026, 12, 10, 9, 30, 0),
            TotalTransactions = 100,
            FlaggedTransactions = 12,
            FraudRate = 0.12m,
            AvgFraudScore = 34.5m,
            AvgProcessingTime = 5,
            MinProcessingTime = 1,
            MaxProcessingTime = 20,
            P95ProcessingTime = 15,
            P99ProcessingTime = 18,
            TotalAuthenticationAttempts = 8,
            SuccessfulAuthentications = 6,
            AuthenticationSuccessRate = 0.75m,
            RuleMetrics = new List<RuleMetrics>
            {
                new()
                {
                    RuleCode = "R001",
                    ExecutionCount = 4,
                    TriggeredCount = 1,
                    TotalExecutionTime = 8
                }
            },
            DatabaseOperationMetrics = new List<OperationMetrics>
            {
                new() { OperationType = "Insert", Count = 2, TotalTime = 10 }
            },
            KafkaOperationMetrics = new List<OperationMetrics>
            {
                new() { OperationType = "Produce", Count = 3, TotalTime = 9 }
            }
        };

        private void SetupSnapshot(MetricsSnapshot snapshot) =>
            _mockMetricsService.Setup(s => s.GetSnapshot()).Returns(snapshot);

        private static JsonElement ToJson(object? value) =>
            JsonSerializer.SerializeToElement(value);

        // ════════════════════════════════════════════════════════════════════════════════
        // SNAPSHOT
        // ════════════════════════════════════════════════════════════════════════════════

        [Fact]
        public void GetMetricsSnapshot_ReturnsOkWithSnapshot()
        {
            var snapshot = BuildSnapshot();
            SetupSnapshot(snapshot);

            var result = _controller.GetMetricsSnapshot();

            var ok = result.Should().BeOfType<OkObjectResult>().Subject;
            ok.Value.Should().BeSameAs(snapshot);
        }

        [Fact]
        public void GetMetricsSnapshot_WhenServiceThrows_Returns500()
        {
            _mockMetricsService.Setup(s => s.GetSnapshot()).Throws(new InvalidOperationException("boom"));

            var result = _controller.GetMetricsSnapshot();

            var error = result.Should().BeOfType<ObjectResult>().Subject;
            error.StatusCode.Should().Be(500);
            ToJson(error.Value).GetProperty("error").GetString().Should().Be("Failed to retrieve metrics");
        }

        // ════════════════════════════════════════════════════════════════════════════════
        // SUMMARY
        // ════════════════════════════════════════════════════════════════════════════════

        [Fact]
        public void GetMetricsSummary_ReturnsPlainTextSummary()
        {
            SetupSnapshot(BuildSnapshot());

            var result = _controller.GetMetricsSummary();

            var content = result.Should().BeOfType<ContentResult>().Subject;
            content.ContentType.Should().Be("text/plain");
            content.Content.Should().Contain("FRAUD DETECTION METRICS");
            content.Content.Should().Contain("Total Transactions:");
        }

        [Fact]
        public void GetMetricsSummary_WhenServiceThrows_Returns500()
        {
            _mockMetricsService.Setup(s => s.GetSnapshot()).Throws(new InvalidOperationException("boom"));

            var result = _controller.GetMetricsSummary();

            _ = result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(500);
        }

        // ════════════════════════════════════════════════════════════════════════════════
        // TRANSACTIONS, PERFORMANCE, AUTHENTICATION
        // ════════════════════════════════════════════════════════════════════════════════

        [Fact]
        public void GetTransactionMetrics_ReturnsTransactionFields()
        {
            SetupSnapshot(BuildSnapshot());

            var result = _controller.GetTransactionMetrics();

            var json = ToJson(result.Should().BeOfType<OkObjectResult>().Subject.Value);
            json.GetProperty("total").GetInt64().Should().Be(100);
            json.GetProperty("flagged").GetInt64().Should().Be(12);
            json.GetProperty("fraudRate").GetDecimal().Should().Be(0.12m);
            json.GetProperty("avgFraudScore").GetDecimal().Should().Be(34.5m);
        }

        [Fact]
        public void GetPerformanceMetrics_ReturnsNestedProcessingTimes()
        {
            SetupSnapshot(BuildSnapshot());

            var result = _controller.GetPerformanceMetrics();

            var processing = ToJson(result.Should().BeOfType<OkObjectResult>().Subject.Value)
                .GetProperty("processingTimeMs");
            processing.GetProperty("avg").GetInt64().Should().Be(5);
            processing.GetProperty("min").GetInt64().Should().Be(1);
            processing.GetProperty("max").GetInt64().Should().Be(20);
            processing.GetProperty("p95").GetInt64().Should().Be(15);
            processing.GetProperty("p99").GetInt64().Should().Be(18);
        }

        [Fact]
        public void GetAuthenticationMetrics_ReturnsAuthenticationFields()
        {
            SetupSnapshot(BuildSnapshot());

            var result = _controller.GetAuthenticationMetrics();

            var json = ToJson(result.Should().BeOfType<OkObjectResult>().Subject.Value);
            json.GetProperty("totalAttempts").GetInt64().Should().Be(8);
            json.GetProperty("successful").GetInt64().Should().Be(6);
            json.GetProperty("successRate").GetDecimal().Should().Be(0.75m);
        }

        // ════════════════════════════════════════════════════════════════════════════════
        // RULES, DATABASE, KAFKA
        // ════════════════════════════════════════════════════════════════════════════════

        [Fact]
        public void GetRuleMetrics_ReturnsOneEntryPerRule()
        {
            SetupSnapshot(BuildSnapshot());

            var result = _controller.GetRuleMetrics();

            var rules = ToJson(result.Should().BeOfType<OkObjectResult>().Subject.Value).GetProperty("rules");
            rules.GetArrayLength().Should().Be(1);
            var rule = rules[0];
            rule.GetProperty("ruleCode").GetString().Should().Be("R001");
            rule.GetProperty("executionCount").GetInt64().Should().Be(4);
            rule.GetProperty("triggeredCount").GetInt64().Should().Be(1);
            rule.GetProperty("avgExecutionTimeMs").GetInt64().Should().Be(2);
        }

        [Fact]
        public void GetDatabaseMetrics_ReturnsOperations()
        {
            SetupSnapshot(BuildSnapshot());

            var result = _controller.GetDatabaseMetrics();

            var operations = ToJson(result.Should().BeOfType<OkObjectResult>().Subject.Value).GetProperty("operations");
            operations.GetArrayLength().Should().Be(1);
            operations[0].GetProperty("operationType").GetString().Should().Be("Insert");
            operations[0].GetProperty("count").GetInt64().Should().Be(2);
        }

        [Fact]
        public void GetKafkaMetrics_ReturnsOperations()
        {
            SetupSnapshot(BuildSnapshot());

            var result = _controller.GetKafkaMetrics();

            var operations = ToJson(result.Should().BeOfType<OkObjectResult>().Subject.Value).GetProperty("operations");
            operations.GetArrayLength().Should().Be(1);
            operations[0].GetProperty("operationType").GetString().Should().Be("Produce");
            operations[0].GetProperty("totalTimeMs").GetInt64().Should().Be(9);
        }

        // ════════════════════════════════════════════════════════════════════════════════
        // FAILURE PATHS (each endpoint returns 500 when the service throws)
        // ════════════════════════════════════════════════════════════════════════════════

        [Theory]
        [InlineData("performance")]
        [InlineData("transactions")]
        [InlineData("authentication")]
        [InlineData("rules")]
        [InlineData("database")]
        [InlineData("kafka")]
        public void MetricEndpoints_WhenServiceThrows_Return500(string endpoint)
        {
            _mockMetricsService.Setup(s => s.GetSnapshot()).Throws(new InvalidOperationException("boom"));

            IActionResult result = endpoint switch
            {
                "performance" => _controller.GetPerformanceMetrics(),
                "transactions" => _controller.GetTransactionMetrics(),
                "authentication" => _controller.GetAuthenticationMetrics(),
                "rules" => _controller.GetRuleMetrics(),
                "database" => _controller.GetDatabaseMetrics(),
                "kafka" => _controller.GetKafkaMetrics(),
                _ => throw new ArgumentOutOfRangeException(nameof(endpoint))
            };

            _ = result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(500);
        }

        // ════════════════════════════════════════════════════════════════════════════════
        // RESET
        // ════════════════════════════════════════════════════════════════════════════════

        [Fact]
        public void ResetMetrics_CallsServiceAndReturnsOk()
        {
            var result = _controller.ResetMetrics();

            _ = result.Should().BeOfType<OkObjectResult>();
            _mockMetricsService.Verify(s => s.Reset(), Times.Once);
        }

        [Fact]
        public void ResetMetrics_WhenServiceThrows_Returns500()
        {
            _mockMetricsService.Setup(s => s.Reset()).Throws(new InvalidOperationException("boom"));

            var result = _controller.ResetMetrics();

            _ = result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(500);
        }
    }
}
