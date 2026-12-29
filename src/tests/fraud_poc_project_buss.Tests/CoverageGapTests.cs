using System.ComponentModel.DataAnnotations;
using FluentAssertions;
using fraud_poc_project_buss.Dto;
using fraud_poc_project_buss.Exceptions;
using fraud_poc_project_buss.Models.Kafka;
using fraud_poc_project_buss.Models.Settings;
using fraud_poc_project_buss.Service;
using Microsoft.Extensions.Options;
using Xunit;

namespace fraud_poc_project_buss.Tests
{
    /// <summary>
    /// Covers the remaining business-layer lines: the null-rules fallback, the null-event guard,
    /// the default values and validation of the Kafka models, and the evaluation exception constructors.
    /// </summary>
    public class CoverageGapTests
    {
        private static IOptions<FraudRulesSettings> Settings() =>
            Options.Create(new FraudRulesSettings { FlagThreshold = 40m, MaxScore = 100m });

        [Fact]
        public void Constructor_WithNullRules_TreatsAsNoRules()
        {
            var service = new FraudEvaluationService(null!, Settings());

            var result = service.Evaluate(new TransactionEventBuilder().Build());

            result.RuleResults.Should().BeEmpty();
            result.FraudScore.Should().Be(0m);
            result.IsFlagged.Should().BeFalse();
        }

        [Fact]
        public void Evaluate_WithNullEvent_ThrowsArgumentNullException()
        {
            var service = new FraudEvaluationService(new List<IFraudRule>(), Settings());

            var act = () => service.Evaluate(null!);

            act.Should().Throw<ArgumentNullException>().WithParameterName("kafkaEvent");
        }

        [Fact]
        public void KafkaSettings_WhenSectionsAreMissing_FailsValidationForEachSection()
        {
            var settings = new KafkaSettings();

            var errors = new List<ValidationResult>();
            var isValid = Validator.TryValidateObject(settings, new ValidationContext(settings), errors, validateAllProperties: true);

            isValid.Should().BeFalse();
            errors.Should().HaveCount(3);
            errors.Select(e => e.ErrorMessage).Should().Contain(new[]
            {
                "BrokerSettings cannot be empty - check settings in your config",
                "ProducerSettings cannot be empty - check settings in your config",
                "ConsumerSettings cannot be empty - check settings in your config"
            });
        }

        [Fact]
        public void DltKafka_NewInstance_HasEmptyStringDefaultsAndDefaultDate()
        {
            var dlt = new DLT_Kafka();

            dlt.Id.Should().Be(0);
            dlt.Topic_Data.Should().BeEmpty();
            dlt.Topic_Schema.Should().BeEmpty();
            dlt.Topic_Name.Should().BeEmpty();
            dlt.Topic_DLT_Name.Should().BeEmpty();
            dlt.MessageData.Should().BeEmpty();
            dlt.Error.Should().BeEmpty();
            dlt.TimeLogged.Should().Be(default(DateTime));
        }

        [Fact]
        public void DltKafka_WhenRequiredFieldsAreEmpty_FailsValidation()
        {
            var dlt = new DLT_Kafka();

            var errors = new List<ValidationResult>();
            var isValid = Validator.TryValidateObject(dlt, new ValidationContext(dlt), errors, validateAllProperties: true);

            isValid.Should().BeFalse();
            errors.Select(e => e.ErrorMessage).Should().Contain(new[]
            {
                "Topic Name cannot be emptpy",
                "Topic DLT Name cannot be emptpy",
                "Error Reason for logging to DLT must be specified"
            });
        }

        [Fact]
        public void FraudEvaluationException_WithMessage_KeepsMessageAndNoInnerException()
        {
            var ex = new FraudEvaluationException("evaluation failed");

            ex.Message.Should().Be("evaluation failed");
            ex.InnerException.Should().BeNull();
        }

        [Fact]
        public void FraudEvaluationException_WithInnerException_KeepsBoth()
        {
            var inner = new InvalidOperationException("rule blew up");

            var ex = new FraudEvaluationException("evaluation failed", inner);

            ex.Message.Should().Be("evaluation failed");
            ex.InnerException.Should().BeSameAs(inner);
        }
    }
}
