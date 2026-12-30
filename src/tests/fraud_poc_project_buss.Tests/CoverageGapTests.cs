using FluentAssertions;
using fraud_poc_project_buss.Exceptions;
using fraud_poc_project_buss.Models.Kafka;
using fraud_poc_project_buss.Models.Settings;
using fraud_poc_project_buss.Service;
using Microsoft.Extensions.Options;
using Xunit;

namespace fraud_poc_project_buss.Tests
{
    /// <summary>
    /// Covers members that the main test classes never reach: null guards, the
    /// null-rules fallback, and constructors of settings, DTO and exception types.
    /// </summary>
    public class CoverageGapTests
    {
        private static IOptions<FraudRulesSettings> EmptyRulesOptions() =>
            Options.Create(new FraudRulesSettings { FlagThreshold = 40m, MaxScore = 100m });

        [Fact]
        public void Evaluate_WithNullTransactionEvent_ThrowsArgumentNullException()
        {
            // Arrange
            var service = new FraudEvaluationService(new List<IFraudRule>(), EmptyRulesOptions());

            // Act
            var act = () => service.Evaluate(null!);

            // Assert
            act.Should().Throw<ArgumentNullException>()
                .WithParameterName("kafkaEvent");
        }

        [Fact]
        public void Constructor_WithNullRules_FallsBackToNoRules()
        {
            // Arrange: a null rule list must not throw, and no rules means nothing is triggered
            var service = new FraudEvaluationService(null!, EmptyRulesOptions());
            var transaction = new TransactionEventBuilder().WithAmount(999m).Build();

            // Act
            var result = service.Evaluate(transaction);

            // Assert
            result.RuleResults.Should().BeEmpty();
            result.IsFlagged.Should().BeFalse();
        }

        [Fact]
        public void FraudEvaluationException_WithMessage_SetsMessage()
        {
            // Act
            var exception = new FraudEvaluationException("rule failed");

            // Assert
            exception.Message.Should().Be("rule failed");
            exception.InnerException.Should().BeNull();
        }

        [Fact]
        public void FraudEvaluationException_WithInnerException_SetsBoth()
        {
            // Arrange
            var inner = new InvalidOperationException("root cause");

            // Act
            var exception = new FraudEvaluationException("rule failed", inner);

            // Assert
            exception.Message.Should().Be("rule failed");
            exception.InnerException.Should().BeSameAs(inner);
        }

        [Fact]
        public void KafkaSettings_DefaultConstruction_LeavesSectionsUnset()
        {
            // Act
            var settings = new KafkaSettings();

            // Assert: sections are required from config, so they start unset
            settings.BrokerSettings.Should().BeNull();
            settings.ProducerSettings.Should().BeNull();
            settings.ConsumerSettings.Should().BeNull();
        }

        [Fact]
        public void DLT_Kafka_DefaultConstruction_HasEmptyStringsAndZeroId()
        {
            // Act
            var dlt = new DLT_Kafka();

            // Assert
            dlt.Id.Should().Be(0);
            dlt.Topic_Name.Should().BeEmpty();
            dlt.Topic_DLT_Name.Should().BeEmpty();
            dlt.Topic_Data.Should().BeEmpty();
            dlt.Topic_Schema.Should().BeEmpty();
            dlt.MessageData.Should().BeEmpty();
            dlt.Error.Should().BeEmpty();
        }
    }
}
