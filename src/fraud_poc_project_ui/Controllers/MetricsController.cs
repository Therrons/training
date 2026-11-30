using System.Diagnostics.CodeAnalysis;
using fraud_poc_project.CustomAttributes;
using fraud_poc_project.Interfaces;
using fraud_poc_project.Services;
using fraud_poc_project_buss.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using fraud_poc_project_buss.Models;

namespace fraud_poc_project.Controllers
{
    /// <summary>
    /// Exposes fraud detection metrics to analysts and testers.
    /// </summary>
    [ApiController]
    [ValidateXss]
    [Authorize(Roles = AuthorizedRoles.AnalystOrTester)]
    [Route("api/metrics")]
    [ExcludeFromCodeCoverage]
    public class MetricsController : ControllerBase
    {
        private readonly IMetricsService _metricsService;
        private readonly ILogger<MetricsController> _logger;

        /// <summary>
        /// Initialises the controller with the metrics service and logger.
        /// </summary>
        public MetricsController(
            IMetricsService metricsService,
            ILogger<MetricsController> logger)
        {
            _metricsService = metricsService;
            _logger = logger;
        }


        /// <summary>
        /// Returns the current metrics snapshot as JSON.
        /// </summary>
        [HttpGet("snapshot")]
        [Authorize(Roles = AuthorizedRoles.AnalystOrTester)]
        [ProducesResponseType(typeof(MetricsSnapshot), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public IActionResult GetMetricsSnapshot()
        {
            _logger.LogInformationOnly("Metrics snapshot requested");

            try
            {
                var snapshot = _metricsService.GetSnapshot();
                return Ok(snapshot);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving metrics snapshot");
                return StatusCode(StatusCodes.Status500InternalServerError,
                    new { error = "Failed to retrieve metrics" });
            }
        }

        /// <summary>
        /// Returns the metrics snapshot as a plain text summary.
        /// </summary>
        [HttpGet("summary")]
        [Authorize(Roles = AuthorizedRoles.AnalystOrTester)]
        [ProducesResponseType(typeof(string), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public IActionResult GetMetricsSummary()
        {
            _logger.LogInformationOnly("Metrics summary requested");

            try
            {
                var snapshot = _metricsService.GetSnapshot();
                return Content(snapshot.ToString(), "text/plain");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving metrics summary");
                return StatusCode(StatusCodes.Status500InternalServerError,
                    new { error = "Failed to retrieve metrics" });
            }
        }

        /// <summary>
        /// Returns transaction totals, fraud rate and average fraud score.
        /// </summary>
        [HttpGet("transactions")]
        [Authorize(Roles = AuthorizedRoles.AnalystOrTester)]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public IActionResult GetTransactionMetrics()
        {
            _logger.LogInformationOnly("Transaction metrics requested");

            try
            {
                var snapshot = _metricsService.GetSnapshot();
                return Ok(new
                {
                    timestamp = snapshot.Timestamp,
                    total = snapshot.TotalTransactions,
                    flagged = snapshot.FlaggedTransactions,
                    fraudRate = snapshot.FraudRate,
                    avgFraudScore = snapshot.AvgFraudScore
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving transaction metrics");
                return StatusCode(StatusCodes.Status500InternalServerError,
                    new { error = "Failed to retrieve transaction metrics" });
            }
        }

        /// <summary>
        /// Returns transaction processing time statistics.
        /// </summary>
        [HttpGet("performance")]
        [Authorize(Roles = AuthorizedRoles.AnalystOrTester)]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public IActionResult GetPerformanceMetrics()
        {
            _logger.LogInformationOnly("Performance metrics requested");

            try
            {
                var snapshot = _metricsService.GetSnapshot();
                return Ok(new
                {
                    timestamp = snapshot.Timestamp,
                    processingTimeMs = new
                    {
                        avg = snapshot.AvgProcessingTime,
                        min = snapshot.MinProcessingTime,
                        max = snapshot.MaxProcessingTime,
                        p95 = snapshot.P95ProcessingTime,
                        p99 = snapshot.P99ProcessingTime
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving performance metrics");
                return StatusCode(StatusCodes.Status500InternalServerError,
                    new { error = "Failed to retrieve performance metrics" });
            }
        }

        /// <summary>
        /// Returns execution and trigger statistics for each fraud rule.
        /// </summary>
        [HttpGet("rules")]
        [Authorize(Roles = AuthorizedRoles.AnalystOrTester)]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public IActionResult GetRuleMetrics()
        {
            _logger.LogInformationOnly("Rule metrics requested");

            try
            {
                var snapshot = _metricsService.GetSnapshot();
                return Ok(new
                {
                    timestamp = snapshot.Timestamp,
                    rules = snapshot.RuleMetrics.Select(r => new
                    {
                        ruleCode = r.RuleCode,
                        executionCount = r.ExecutionCount,
                        triggeredCount = r.TriggeredCount,
                        triggeredRate = r.TriggeredRate,
                        avgExecutionTimeMs = r.AvgExecutionTime
                    })
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving rule metrics");
                return StatusCode(StatusCodes.Status500InternalServerError,
                    new { error = "Failed to retrieve rule metrics" });
            }
        }

        /// <summary>
        /// Returns login attempt totals and the success rate.
        /// </summary>
        [HttpGet("authentication")]
        [Authorize(Roles = AuthorizedRoles.AnalystOrTester)]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public IActionResult GetAuthenticationMetrics()
        {
            _logger.LogInformationOnly("Authentication metrics requested");

            try
            {
                var snapshot = _metricsService.GetSnapshot();
                return Ok(new
                {
                    timestamp = snapshot.Timestamp,
                    totalAttempts = snapshot.TotalAuthenticationAttempts,
                    successful = snapshot.SuccessfulAuthentications,
                    successRate = snapshot.AuthenticationSuccessRate
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving authentication metrics");
                return StatusCode(StatusCodes.Status500InternalServerError,
                    new { error = "Failed to retrieve authentication metrics" });
            }
        }

        /// <summary>
        /// Returns timing statistics for database operations.
        /// </summary>
        [HttpGet("database")]
        [Authorize(Roles = AuthorizedRoles.AnalystOrTester)]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public IActionResult GetDatabaseMetrics()
        {
            _logger.LogInformationOnly("Database metrics requested");

            try
            {
                var snapshot = _metricsService.GetSnapshot();
                return Ok(new
                {
                    timestamp = snapshot.Timestamp,
                    operations = snapshot.DatabaseOperationMetrics.Select(m => new
                    {
                        operationType = m.OperationType,
                        count = m.Count,
                        totalTimeMs = m.TotalTime,
                        avgTimeMs = m.AvgTime
                    })
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving database metrics");
                return StatusCode(StatusCodes.Status500InternalServerError,
                    new { error = "Failed to retrieve database metrics" });
            }
        }

        /// <summary>
        /// Returns timing statistics for Kafka operations.
        /// </summary>
        [HttpGet("kafka")]
        [Authorize(Roles = AuthorizedRoles.AnalystOrTester)]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public IActionResult GetKafkaMetrics()
        {
            _logger.LogInformationOnly("Kafka metrics requested");

            try
            {
                var snapshot = _metricsService.GetSnapshot();
                return Ok(new
                {
                    timestamp = snapshot.Timestamp,
                    operations = snapshot.KafkaOperationMetrics.Select(m => new
                    {
                        operationType = m.OperationType,
                        count = m.Count,
                        totalTimeMs = m.TotalTime,
                        avgTimeMs = m.AvgTime
                    })
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving Kafka metrics");
                return StatusCode(StatusCodes.Status500InternalServerError,
                    new { error = "Failed to retrieve Kafka metrics" });
            }
        }

        /// <summary>
        /// Reset all metrics (testing only).
        /// </summary>
        [HttpPost("reset")]
        [Authorize(Roles = AuthorizedRoles.AnalystOrTester)]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public IActionResult ResetMetrics()
        {
            _logger.LogWarning("Metrics reset requested - clearing all data");

            try
            {
                _metricsService.Reset();
                return Ok(new { message = "Metrics reset successfully" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error resetting metrics");
                return StatusCode(StatusCodes.Status500InternalServerError,
                    new { error = "Failed to reset metrics" });
            }
        }
    }
}
