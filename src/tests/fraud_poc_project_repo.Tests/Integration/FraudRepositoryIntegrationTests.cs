using FluentAssertions;
using fraud_poc_project_buss.Dto;
using fraud_poc_project_repo;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace fraud_poc_project_repo.Tests.Integration
{
    // Runs the repository against a real Postgres database with the schema already created by the application's startup scripts.
    // Connection: FRAUD_IT_CONNECTION environment variable, or the local development database by default.
    // Each test uses its own customer ID and removes its rows afterwards.
    // Exclude these from a quick unit run with: --filter "Category!=Integration"
    [Trait("Category", "Integration")]
    public class FraudRepositoryIntegrationTests : IAsyncLifetime
    {
        private const string Schema = "fr";

        private static readonly string ConnectionString =
            Environment.GetEnvironmentVariable("FRAUD_IT_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=fraud_db;Username=postgres;Password=postgres;SSL Mode=Disable";

        private readonly string _customerId = "IT-" + Guid.NewGuid().ToString("N");
        private readonly FraudRepository _repository;
        private readonly CustomerHistoryProvider _historyProvider;

        public FraudRepositoryIntegrationTests()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:PostgreSQL"] = ConnectionString,
                    ["Database:DBSchema"] = Schema
                })
                .Build();

            _repository = new FraudRepository(configuration, NullLogger<FraudRepository>.Instance);
            _historyProvider = new CustomerHistoryProvider(ConnectionString, Schema, NullLogger<CustomerHistoryProvider>.Instance);
        }

        public Task InitializeAsync() => Task.CompletedTask;

        public async Task DisposeAsync()
        {
            // Rule results are removed by the foreign key cascade
            await using var conn = new NpgsqlConnection(ConnectionString);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                $"DELETE FROM \"{Schema}\".fraud_event WHERE customer_id = @customer", conn);
            cmd.Parameters.AddWithValue("customer", _customerId);
            await cmd.ExecuteNonQueryAsync();
        }

        private FraudEventRecord NewEvent(Guid transactionId, decimal amount, DateTime transactionTime,
            bool flagged = true, int score = 50, string? rulesHash = "hash-a")
        {
            return new FraudEventRecord
            {
                Event = new TransactionEvent
                {
                    KafkaTopic = "it-topic",
                    TransactionId = transactionId,
                    CustomerId = _customerId,
                    AccountId = "ACC-IT",
                    Amount = amount,
                    Currency = "ZAR",
                    TransactionType = "POS",
                    Channel = "InStore",
                    CountryCode = "ZA",
                    MerchantCategory = "retail",
                    TransactionTime = transactionTime
                },
                IsFlagged = flagged,
                FraudScore = score,
                FlaggedReason = flagged ? "VELOCITY" : null,
                RulesConfigHash = rulesHash,
                RuleResults = new List<FraudRuleSetRecord>
                {
                    new()
                    {
                        RuleCode = "VELOCITY",
                        RuleDescription = "Too many transactions",
                        IsTriggered = flagged,
                        ScoreContribution = flagged ? 30m : 0m,
                        Evidence = flagged ? "6 transactions within 10 minute(s), limit 5" : null
                    },
                    new()
                    {
                        RuleCode = "HIGH_AMOUNT",
                        RuleDescription = "Amount above threshold",
                        IsTriggered = false,
                        ScoreContribution = 0m
                    }
                }
            };
        }

        private static DateTime UtcNowSeconds() => DateTime.UtcNow.AddTicks(-(DateTime.UtcNow.Ticks % TimeSpan.TicksPerSecond));

        [Fact]
        public async Task SaveFraudEvaluationAsync_PersistsTheEventAndItsRuleResults()
        {
            var transactionId = Guid.NewGuid();
            var id = await _repository.SaveFraudEvaluationAsync(NewEvent(transactionId, 9000m, UtcNowSeconds()));

            id.Should().BeGreaterThan(0);

            var events = (await _repository.QueryFraudEventsAsync(new FraudQueryDto { CustomerId = _customerId })).ToList();
            events.Should().ContainSingle();
            events[0].Event.TransactionId.Should().Be(transactionId);
            events[0].IsFlagged.Should().BeTrue();
            events[0].RulesConfigHash.Should().Be("hash-a");

            var rules = (await _repository.GetRuleResultsForEventAsync(id)).ToList();
            rules.Should().HaveCount(2);
            rules.Single(r => r.RuleCode == "VELOCITY").Evidence.Should().Be("6 transactions within 10 minute(s), limit 5");
            rules.Single(r => r.RuleCode == "HIGH_AMOUNT").Evidence.Should().BeNull();
        }

        [Fact]
        public async Task SaveFraudEvaluationAsync_SavingTheSameTransactionAgain_UpdatesWithoutDuplicating()
        {
            var transactionId = Guid.NewGuid();
            var time = UtcNowSeconds();

            var firstId = await _repository.SaveFraudEvaluationAsync(NewEvent(transactionId, 100m, time, flagged: true, score: 50, rulesHash: "hash-a"));
            var secondId = await _repository.SaveFraudEvaluationAsync(NewEvent(transactionId, 100m, time, flagged: false, score: 10, rulesHash: "hash-b"));

            secondId.Should().Be(firstId, "the same transaction keeps its event row");

            var events = (await _repository.QueryFraudEventsAsync(new FraudQueryDto { CustomerId = _customerId })).ToList();
            events.Should().ContainSingle();
            events[0].IsFlagged.Should().BeFalse();
            events[0].RulesConfigHash.Should().Be("hash-b");

            var rules = await _repository.GetRuleResultsForEventAsync(firstId);
            rules.Should().HaveCount(2, "rule results are one per event and rule, so re-saving must not add rows");
        }

        [Fact]
        public async Task QueryFraudEventsAsync_FlaggedOnlyFilter_ReturnsOnlyFlaggedEvents()
        {
            var time = UtcNowSeconds();
            await _repository.SaveFraudEvaluationAsync(NewEvent(Guid.NewGuid(), 100m, time, flagged: true));
            await _repository.SaveFraudEvaluationAsync(NewEvent(Guid.NewGuid(), 100m, time.AddSeconds(-1), flagged: false));

            var flagged = (await _repository.QueryFraudEventsAsync(
                new FraudQueryDto { CustomerId = _customerId, IsFlaggedOnly = true })).ToList();

            flagged.Should().ContainSingle();
            flagged[0].IsFlagged.Should().BeTrue();
        }

        [Fact]
        public async Task QueryFraudEventsAsync_Paging_ReturnsTheRequestedPage()
        {
            // Newest first: the second page of size 1 is the middle transaction
            var time = UtcNowSeconds();
            var ids = new List<Guid>();
            for (var i = 0; i < 3; i++)
            {
                var id = Guid.NewGuid();
                ids.Add(id);
                await _repository.SaveFraudEvaluationAsync(NewEvent(id, 100m, time.AddMinutes(-i)));
            }

            var secondPage = (await _repository.QueryFraudEventsAsync(
                new FraudQueryDto { CustomerId = _customerId, Page = 2, PageSize = 1 })).ToList();

            secondPage.Should().ContainSingle();
            secondPage[0].Event.TransactionId.Should().Be(ids[1]);
        }

        [Fact]
        public async Task GetRuleResultsForEventAsync_UnknownEvent_ReturnsEmpty()
        {
            var rules = await _repository.GetRuleResultsForEventAsync(-1);

            rules.Should().BeEmpty();
        }

        [Fact]
        public async Task CustomerHistoryProvider_CountsOnlyEarlierTransactionsInTheWindows()
        {
            var now = UtcNowSeconds();
            var currentId = Guid.NewGuid();

            await _repository.SaveFraudEvaluationAsync(NewEvent(Guid.NewGuid(), 100m, now.AddMinutes(-2), flagged: false));
            await _repository.SaveFraudEvaluationAsync(NewEvent(Guid.NewGuid(), 300m, now.AddMinutes(-30), flagged: false));
            await _repository.SaveFraudEvaluationAsync(NewEvent(Guid.NewGuid(), 999m, now.AddDays(-40), flagged: false));
            await _repository.SaveFraudEvaluationAsync(NewEvent(currentId, 500m, now, flagged: false));

            var history = await _historyProvider.GetHistoryAsync(
                _customerId, currentId, now,
                velocityFrom: now.AddMinutes(-10),
                lookbackFrom: now.AddDays(-30));

            history.RecentCount.Should().Be(1, "only the transaction two minutes earlier is inside the 10-minute window");
            history.BaselineCount.Should().Be(2, "the 40-day-old transaction is outside the 30-day lookback");
            history.AverageAmount.Should().Be(200m, "the average of 100 and 300, excluding the current 500");
        }

        [Fact]
        public async Task CustomerHistoryProvider_NoEarlierTransactions_ReturnsZeros()
        {
            var history = await _historyProvider.GetHistoryAsync(
                _customerId, Guid.NewGuid(), UtcNowSeconds(),
                velocityFrom: UtcNowSeconds().AddMinutes(-10),
                lookbackFrom: UtcNowSeconds().AddDays(-30));

            history.RecentCount.Should().Be(0);
            history.BaselineCount.Should().Be(0);
            history.AverageAmount.Should().Be(0m);
        }

        [Fact]
        public async Task SaveDBDltErrorAsync_WritesADeadLetterRow()
        {
            var marker = "it-" + Guid.NewGuid().ToString("N");

            await _repository.SaveDBDltErrorAsync("it-topic", marker, "test failure");

            await using var conn = new NpgsqlConnection(ConnectionString);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                $"SELECT COUNT(*) FROM \"{Schema}\".dlt_kafka WHERE message_data = @marker AND error = @error", conn);
            cmd.Parameters.AddWithValue("marker", marker);
            cmd.Parameters.AddWithValue("error", "test failure");

            var count = (long)(await cmd.ExecuteScalarAsync())!;
            count.Should().Be(1);

            // Remove the test row
            await using var cleanup = new NpgsqlCommand(
                $"DELETE FROM \"{Schema}\".dlt_kafka WHERE message_data = @marker", conn);
            cleanup.Parameters.AddWithValue("marker", marker);
            await cleanup.ExecuteNonQueryAsync();
        }
    }
}
