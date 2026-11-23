using Confluent.Kafka;
using FluentAssertions;
using fraud_poc_project.Interfaces;
using fraud_poc_project.Kafka.Consumer;
using fraud_poc_project_buss.Dto;
using fraud_poc_project_buss.Interfaces;
using fraud_poc_project_buss.Models.Kafka;
using fraud_poc_project_buss.Models.Settings;
using fraud_poc_project_repo.Exceptions;
using fraud_poc_project_repo.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Polly;
using Polly.Registry;
using Xunit;

namespace fraud_poc_project.Tests.Kafka
{
    // Tests the message handling of FraudConsumerWorker without a broker.
    // The worker's batch and transaction methods are called directly with ConsumeResult objects.
    public class FraudConsumerWorkerTests
    {
        private sealed class Harness
        {
            public Mock<IFraudEvaluationService> Evaluation { get; } = new();
            public Mock<IFraudRepository> Repository { get; } = new();
            public Mock<IMetricsService> Metrics { get; } = new();
            public Mock<IFraudProducer> Producer { get; } = new();
            public FraudConsumerWorker Worker { get; set; } = null!;
        }

        private static Harness Build(int concurrency = 1, bool sequential = true)
        {
            var harness = new Harness();

            harness.Repository.Setup(r => r.SaveFraudEvaluationAsync(It.IsAny<FraudEventRecord>())).ReturnsAsync(1L);
            harness.Repository.Setup(r => r.SaveDBDltErrorAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Task.CompletedTask);
            harness.Producer.Setup(p => p.ProduceDltAsync<TransactionEvent>(It.IsAny<TransactionEvent>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            // Evaluation returns a result for each transaction, with one rule that did not trigger
            harness.Evaluation.Setup(e => e.EvaluateAsync(It.IsAny<TransactionEvent>()))
                .ReturnsAsync((TransactionEvent tx) => new FraudEventRecord
                {
                    Event = tx,
                    IsFlagged = false,
                    FraudScore = 0m,
                    RuleResults = new List<FraudRuleSetRecord>
                    {
                        new() { RuleCode = "HIGH_AMOUNT", IsTriggered = false, ScoreContribution = 0m }
                    }
                });

            // No retries in tests, so a failure reaches the dead-letter handling immediately
            var pipelines = new ResiliencePipelineRegistry<string>();
            pipelines.GetOrAddPipeline("exception", builder => builder.AddTimeout(TimeSpan.FromSeconds(30)));

            var services = new ServiceCollection();
            services.AddScoped<IFraudRepository>(_ => harness.Repository.Object);
            var scopeFactory = services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

            var consumerSettings = new FraudKafkaConsumerSettings
            {
                TransactionTopic = "poc-fraud-dev",
                TransactionTopicDtl = "poc-fraud-dev-dtl",
                Concurrency = concurrency,
                SequentialProcessing = sequential
            };

            var worker = new FraudConsumerWorker(
                Options.Create(new FraudKafkaBrokerSettings { BootstrapServers = "localhost:9094" }),
                Options.Create(consumerSettings),
                Options.Create(new AppSettings { ApplicationName = "fraud-it", GroupId = "fraud-it-group" }),
                pipelines,
                scopeFactory,
                harness.Evaluation.Object,
                harness.Metrics.Object,
                harness.Producer.Object,
                NullLogger<FraudConsumerWorker>.Instance);

            harness.Worker = worker;
            return harness;
        }

        private static (TransactionEvent transactionEvent, ConsumeResult<string, byte[]> transactionEventAsBits) Item(string? customerId = null)
        {
            var transaction = new TransactionEvent
            {
                KafkaTopic = "poc-fraud-dev",
                CustomerId = customerId ?? "CUST-" + Guid.NewGuid().ToString("N"),
                TransactionId = Guid.NewGuid(),
                Amount = 100m,
                TransactionType = "POS",
                TransactionTime = DateTime.UtcNow
            };
            return (transaction, new ConsumeResult<string, byte[]>());
        }

        [Fact]
        public async Task HandleTransactionAsync_ValidTransaction_SavesTheEventAndRecordsMetrics()
        {
            var harness = Build();
            var item = Item();

            await harness.Worker.HandleTransactionAsync(item, CancellationToken.None);

            harness.Repository.Verify(r => r.SaveFraudEvaluationAsync(It.IsAny<FraudEventRecord>()), Times.Once);
            harness.Metrics.Verify(m => m.RecordTransactionProcessed(false, 0m, It.IsAny<long>()), Times.Once);
            harness.Metrics.Verify(m => m.RecordRuleExecution("HIGH_AMOUNT", false, It.IsAny<long>()), Times.Once);
            harness.Producer.Verify(p => p.ProduceDltAsync<TransactionEvent>(It.IsAny<TransactionEvent>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task HandleTransactionAsync_EvaluationReturnsNothing_SendsTheTransactionToTheDeadLetterTopic()
        {
            var harness = Build();
            harness.Evaluation.Setup(e => e.EvaluateAsync(It.IsAny<TransactionEvent>()))
                .ReturnsAsync((FraudEventRecord?)null);
            var item = Item();

            await harness.Worker.HandleTransactionAsync(item, CancellationToken.None);

            harness.Producer.Verify(p => p.ProduceDltAsync(
                It.Is<TransactionEvent>(t => t.TransactionId == item.transactionEvent.TransactionId),
                It.IsAny<CancellationToken>()), Times.Once);
            harness.Repository.Verify(r => r.SaveFraudEvaluationAsync(It.IsAny<FraudEventRecord>()), Times.Never);
        }

        [Fact]
        public async Task HandleTransactionAsync_RepositoryFails_WritesToTheDeadLetterTable()
        {
            var harness = Build();
            harness.Repository.Setup(r => r.SaveFraudEvaluationAsync(It.IsAny<FraudEventRecord>()))
                .ThrowsAsync(new FraudRepositoryException("database unavailable"));

            await harness.Worker.HandleTransactionAsync(Item(), CancellationToken.None);

            harness.Repository.Verify(r => r.SaveDBDltErrorAsync(
                "poc-fraud-dev", It.Is<string>(m => m.Contains("TransactionId")), It.Is<string>(e => e.StartsWith("Database error"))),
                Times.Once);
        }

        [Fact]
        public async Task HandleTransactionAsync_UnexpectedError_WritesToTheDeadLetterTable()
        {
            var harness = Build();
            harness.Evaluation.Setup(e => e.EvaluateAsync(It.IsAny<TransactionEvent>()))
                .ThrowsAsync(new InvalidOperationException("boom"));

            await harness.Worker.HandleTransactionAsync(Item(), CancellationToken.None);

            harness.Repository.Verify(r => r.SaveDBDltErrorAsync(
                "poc-fraud-dev", It.IsAny<string>(), It.Is<string>(e => e.StartsWith("Unexpected error"))),
                Times.Once);
        }

        [Fact]
        public async Task HandleTransactionAsync_CancelledBeforeStart_DoesNotEvaluate()
        {
            var harness = Build();
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            await harness.Worker.HandleTransactionAsync(Item(), cancellation.Token);

            harness.Evaluation.Verify(e => e.EvaluateAsync(It.IsAny<TransactionEvent>()), Times.Never);
        }

        [Fact]
        public async Task HandleBatchTransactionSequentialAsync_ProcessesEveryMessage()
        {
            var harness = Build(sequential: true);
            var batch = new List<(TransactionEvent, ConsumeResult<string, byte[]>)> { Item(), Item(), Item() };

            await harness.Worker.HandleBatchTransactionSequentialAsync(batch, CancellationToken.None);

            harness.Evaluation.Verify(e => e.EvaluateAsync(It.IsAny<TransactionEvent>()), Times.Exactly(3));
            harness.Repository.Verify(r => r.SaveFraudEvaluationAsync(It.IsAny<FraudEventRecord>()), Times.Exactly(3));
        }

        [Fact]
        public async Task HandleBatchTransactionSequentialAsync_OneFailingMessage_DoesNotStopTheRest()
        {
            var harness = Build(sequential: true);
            var failing = Item();
            harness.Evaluation.Setup(e => e.EvaluateAsync(It.Is<TransactionEvent>(t => t.TransactionId == failing.transactionEvent.TransactionId)))
                .ThrowsAsync(new InvalidOperationException("bad message"));
            var batch = new List<(TransactionEvent, ConsumeResult<string, byte[]>)> { Item(), failing, Item() };

            await harness.Worker.HandleBatchTransactionSequentialAsync(batch, CancellationToken.None);

            harness.Repository.Verify(r => r.SaveFraudEvaluationAsync(It.IsAny<FraudEventRecord>()), Times.Exactly(2),
                "the two good messages are saved");
            harness.Repository.Verify(r => r.SaveDBDltErrorAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Once,
                "the failing message goes to the dead-letter table");
        }

        [Fact]
        public async Task HandleBatchTransactionSequentialAsync_SkipsMessagesWithoutATransaction()
        {
            var harness = Build(sequential: true);
            var batch = new List<(TransactionEvent, ConsumeResult<string, byte[]>)>
            {
                ((TransactionEvent)null!, new ConsumeResult<string, byte[]>()),
                Item()
            };

            await harness.Worker.HandleBatchTransactionSequentialAsync(batch, CancellationToken.None);

            harness.Evaluation.Verify(e => e.EvaluateAsync(It.IsAny<TransactionEvent>()), Times.Once);
        }

        [Fact]
        public async Task HandleBatchTransactionSequentialAsync_NullOrEmptyBatch_DoesNothing()
        {
            var harness = Build(sequential: true);

            await harness.Worker.HandleBatchTransactionSequentialAsync(null!, CancellationToken.None);
            await harness.Worker.HandleBatchTransactionSequentialAsync(new(), CancellationToken.None);

            harness.Evaluation.Verify(e => e.EvaluateAsync(It.IsAny<TransactionEvent>()), Times.Never);
        }

        [Fact]
        public async Task HandleBatchTransactionNonSequentialAsync_ProcessesEveryMessage()
        {
            var harness = Build(concurrency: 2, sequential: false);
            var batch = new List<(TransactionEvent, ConsumeResult<string, byte[]>)> { Item(), Item(), Item() };

            await harness.Worker.HandleBatchTransactionNonSequentialAsync(batch, CancellationToken.None);

            harness.Repository.Verify(r => r.SaveFraudEvaluationAsync(It.IsAny<FraudEventRecord>()), Times.Exactly(3));
        }

        [Fact]
        public async Task HandleBatchTransactionNonSequentialAsync_EmptyBatch_DoesNothing()
        {
            var harness = Build(concurrency: 2, sequential: false);

            await harness.Worker.HandleBatchTransactionNonSequentialAsync(new(), CancellationToken.None);

            harness.Evaluation.Verify(e => e.EvaluateAsync(It.IsAny<TransactionEvent>()), Times.Never);
        }
    }
}
