using Confluent.Kafka;
using FluentAssertions;
using fraud_poc_project_buss.Helper;
using fraud_poc_project_buss.Models.Kafka;
using Microsoft.Extensions.Logging;
using System.Text;
using Xunit;

namespace fraud_poc_project_buss.Tests.Helper
{
    public class ExtensionsHelperTests
    {
        // Records every log entry so the tests can check the level and message
        private sealed class RecordingLogger<T> : ILogger<T>
        {
            public bool Enabled { get; set; } = true;
            public List<(LogLevel Level, string Message)> Entries { get; } = new();

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => Enabled;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                Entries.Add((logLevel, formatter(state, exception)));
            }
        }

        [Fact]
        public void SensitiveDataCompare_EqualValues_ReturnsTrue()
        {
            "secret".SensitiveDataCompare("secret").Should().BeTrue();
        }

        [Fact]
        public void SensitiveDataCompare_DifferentValues_ReturnsFalse()
        {
            "secret".SensitiveDataCompare("secreT").Should().BeFalse();
        }

        [Fact]
        public void StreamByteKeyValueToStringKeyValue_DecodesTheUtf8Value()
        {
            var message = new Message<string, byte[]> { Key = "key-1", Value = Encoding.UTF8.GetBytes("hello") };

            var result = message.StreamByteKeyValueToStringKeyValue();

            result.Key.Should().Be("key-1");
            result.Value.Should().Be("hello");
        }

        [Fact]
        public void StreamByteKeyValueToStringKeyValue_NullMessage_ReturnsEmptyKeyAndValue()
        {
            Message<string, byte[]>? message = null;

            var result = message!.StreamByteKeyValueToStringKeyValue();

            result.Key.Should().BeEmpty();
            result.Value.Should().BeEmpty();
        }

        [Fact]
        public void ValidateOptions_WithRequiredFieldsFilled_DoesNotThrow()
        {
            var settings = new FraudKafkaBrokerSettings { BootstrapServers = "localhost:9094" };

            var act = () => ExtensionsHelper.ValidateOptions(settings);

            act.Should().NotThrow();
        }

        [Fact]
        public void ValidateOptions_WithEmptyRequiredField_ThrowsWithTheValidationMessage()
        {
            var settings = new FraudKafkaBrokerSettings { BootstrapServers = "" };

            var act = () => ExtensionsHelper.ValidateOptions(settings);

            act.Should().Throw<ApplicationException>().WithMessage("*BootstrapServers*");
        }

        [Theory]
        [InlineData("2026-11-19 12:30:00", 2026, 11, 19, 12, 30, 0)]
        [InlineData("2024-02-29 00:00:01", 2024, 2, 29, 0, 0, 1)]
        public void ToDateTimeFromYyyyMmDdHhMmSs_ValidText_ReturnsTheDateTime(
            string text, int year, int month, int day, int hour, int minute, int second)
        {
            var expected = new DateTime(year, month, day, hour, minute, second);

            text.ToDateTimeFromYyyyMmDdHhMmSs().Should().Be(expected);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        [InlineData("19/11/2026 12:30")]
        [InlineData("2026-13-01 00:00:00")]
        public void ToDateTimeFromYyyyMmDdHhMmSs_BlankOrInvalidText_ReturnsNull(string? text)
        {
            text!.ToDateTimeFromYyyyMmDdHhMmSs().Should().BeNull();
        }

        [Fact]
        public void CreateAdminClientConfig_CopiesTheBrokerSettings()
        {
            var settings = new FraudKafkaBrokerSettings
            {
                BootstrapServers = "broker:9092",
                SaslUserName = "user",
                SaslPassword = "password",
                SaslMechanism = SaslMechanism.Plain,
                SecurityProtocol = SecurityProtocol.SaslSsl,
                AllowAutoCreateTopics = true
            };

            var config = settings.CreateAdminClientConfig();

            config.BootstrapServers.Should().Be("broker:9092");
            config.SaslUsername.Should().Be("user");
            config.SaslPassword.Should().Be("password");
            config.SaslMechanism.Should().Be(SaslMechanism.Plain);
            config.SecurityProtocol.Should().Be(SecurityProtocol.SaslSsl);
            config.AllowAutoCreateTopics.Should().BeTrue();
            config.SslEndpointIdentificationAlgorithm.Should().Be(SslEndpointIdentificationAlgorithm.None);
        }

        [Fact]
        public void LogInformationOnly_WhenInformationIsEnabled_Logs()
        {
            var logger = new RecordingLogger<ExtensionsHelperTests>();

            logger.LogInformationOnly("started");

            logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Information);
        }

        [Fact]
        public void LogInformationOnly_WhenInformationIsDisabled_DoesNotLog()
        {
            var logger = new RecordingLogger<ExtensionsHelperTests> { Enabled = false };

            logger.LogInformationOnly("started");

            logger.Entries.Should().BeEmpty();
        }

        [Fact]
        public void LogSensitiveData_OnlyLogsInDebugBuilds()
        {
            var logger = new RecordingLogger<ExtensionsHelperTests>();

            logger.LogSensitiveData("customer details");

            if (ExtensionsHelper.IsDebugMode)
                logger.Entries.Should().ContainSingle();
            else
                logger.Entries.Should().BeEmpty();
        }

        [Theory]
        [InlineData(SyslogLevel.Emergency, LogLevel.Error)]
        [InlineData(SyslogLevel.Error, LogLevel.Error)]
        [InlineData(SyslogLevel.Warning, LogLevel.Warning)]
        [InlineData(SyslogLevel.Notice, LogLevel.Information)]
        [InlineData(SyslogLevel.Debug, LogLevel.Debug)]
        public void LogKafkaMessage_MapsTheSyslogLevel(SyslogLevel syslogLevel, LogLevel expected)
        {
            var logger = new RecordingLogger<ExtensionsHelperTests>();

            logger.LogKafkaMessage(new LogMessage("client", syslogLevel, "fac", "broker message"));

            logger.Entries.Should().ContainSingle(e => e.Level == expected);
        }

        [Fact]
        public void LogKafkaError_FatalError_LogsCritical()
        {
            var logger = new RecordingLogger<ExtensionsHelperTests>();

            logger.LogKafkaError(new Error(ErrorCode.Local_Fail, "broker gone", true));

            logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Critical);
        }

        [Fact]
        public void LogKafkaError_NonFatalError_LogsError()
        {
            var logger = new RecordingLogger<ExtensionsHelperTests>();

            logger.LogKafkaError(new Error(ErrorCode.Local_Fail, "retrying", false));

            logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error);
        }
    }
}
