using Confluent.Kafka;
using FluentAssertions;
using fraud_poc_project_buss.Dto;
using fraud_poc_project_buss.Models.Kafka;
using fraud_poc_project_buss.Models.Settings;
using fraud_poc_project_repo.Kafka;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Text.Json;
using Xunit;

namespace fraud_poc_project_repo.Tests.Integration
{
    // Publishes a transaction with FraudProducer to a real Kafka broker, then reads it back with a plain consumer.
    // Settings: FRAUD_IT_KAFKA_BOOTSTRAP, FRAUD_IT_KAFKA_USER, FRAUD_IT_KAFKA_PASSWORD and FRAUD_IT_KAFKA_TOPIC.
    // The defaults match the local development configuration (appsettings.LOC.json).
    // The topic must already exist, because automatic topic creation is off.
    [Trait("Category", "Integration")]
    public class FraudProducerIntegrationTests
    {
        private static readonly string BootstrapServers =
            Environment.GetEnvironmentVariable("FRAUD_IT_KAFKA_BOOTSTRAP") ?? "localhost:9094";

        private static readonly string KafkaUser =
            Environment.GetEnvironmentVariable("FRAUD_IT_KAFKA_USER") ?? "kafka-admin";

        private static readonly string KafkaPassword =
            Environment.GetEnvironmentVariable("FRAUD_IT_KAFKA_PASSWORD") ?? "kafka-admin-pass";

        private static readonly string Topic =
            Environment.GetEnvironmentVariable("FRAUD_IT_KAFKA_TOPIC") ?? "poc-fraud-dev";

        private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };

        private static FraudKafkaBrokerSettings BrokerSettings() => new()
        {
            BootstrapServers = BootstrapServers,
            SaslUserName = KafkaUser,
            SaslPassword = KafkaPassword,
            SaslMechanism = SaslMechanism.Plain,
            SecurityProtocol = SecurityProtocol.SaslPlaintext,
            AllowAutoCreateTopics = false
        };

        [Fact]
        public async Task ProduceAsync_ThenConsume_ReturnsTheSameTransaction()
        {
            var customerId = "IT-" + Guid.NewGuid().ToString("N");
            var transactionId = Guid.NewGuid();
            var transaction = new TransactionEvent
            {
                KafkaTopic = Topic,
                CustomerId = customerId,
                TransactionId = transactionId,
                AccountId = "ACC-IT",
                Amount = 123.45m,
                Currency = "ZAR",
                TransactionType = "POS",
                CountryCode = "ZA",
                TransactionTime = DateTime.UtcNow,
                CorrelationId = Guid.NewGuid()
            };

            using var producer = new FraudProducer(
                Options.Create(BrokerSettings()),
                Options.Create(new FraudKafkaProducerSettings()),
                Options.Create(new fraud_poc_project_buss.Models.Settings.AppSettings { ApplicationName = "fraud-it" }),
                NullLogger<FraudProducer>.Instance);

            var published = await producer.ProduceAsync(transaction);

            published.Should().BeTrue("the broker should persist the message");

            var received = ConsumeUntil(customerId, TimeSpan.FromSeconds(60));

            received.Should().NotBeNull("the published transaction should be readable from the topic");
            received!.TransactionId.Should().Be(transactionId);
            received.Amount.Should().Be(123.45m);
            received.CustomerId.Should().Be(customerId);
        }

        // Reads from the start of the topic with a fresh consumer group until the customer's message appears.
        private static TransactionEvent? ConsumeUntil(string customerId, TimeSpan timeout)
        {
            var config = new ConsumerConfig
            {
                BootstrapServers = BootstrapServers,
                SaslUsername = KafkaUser,
                SaslPassword = KafkaPassword,
                SaslMechanism = SaslMechanism.Plain,
                SecurityProtocol = SecurityProtocol.SaslPlaintext,
                GroupId = "it-" + Guid.NewGuid().ToString("N"),
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false
            };

            using var consumer = new ConsumerBuilder<string, byte[]>(config).Build();
            consumer.Subscribe(Topic);

            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                var result = consumer.Consume(TimeSpan.FromSeconds(2));
                if (result?.Message?.Value == null)
                    continue;

                var transaction = JsonSerializer.Deserialize<TransactionEvent>(result.Message.Value, ReadOptions);
                if (transaction?.CustomerId == customerId)
                    return transaction;
            }

            return null;
        }
    }
}
