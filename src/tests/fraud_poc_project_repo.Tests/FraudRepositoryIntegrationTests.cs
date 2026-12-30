using FluentAssertions;
using fraud_poc_project_buss.Dto;
using fraud_poc_project_buss.Tests;
using fraud_poc_project_repo.Exceptions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace fraud_poc_project_repo.Tests
{
    /// <summary>
    /// Integration tests for FraudRepository against a real PostgreSQL database.
    /// They need the local stack running (docker compose, PostgreSQL on localhost:5432 with the
    /// fraud_db database created and the schema migrated by the API). Override the connection with
    /// the FRAUD_TEST_PG environment variable.
    /// Each test uses its own customer ID or topic name and deletes its rows when it finishes.
    /// </summary>
    public class FraudRepositoryIntegrationTests : IDisposable
    {
        private const string Schema = "fr";

        private static readonly string ConnectionString =
            Environment.GetEnvironmentVariable("FRAUD_TEST_PG")
            ?? "Host=localhost;Port=5432;Database=fraud_db;Username=postgres;Password=postgres;SSL Mode=Disable;Trust Server Certificate=true";

        private readonly string _customerId = "it-" + Guid.NewGuid().ToString("N");
        private readonly string _topic = "it-topic-" + Guid.NewGuid().ToString("N");
        private readonly FraudRepository _repository = CreateRepository(Schema);

        public void Dispose()
        {
            using var conn = new NpgsqlConnection(ConnectionString);
            conn.Open();

            using (var rules = new NpgsqlCommand(
                $"DELETE FROM \"{Schema}\".fraud_rule_result WHERE fraud_event_id IN " +
                $"(SELECT id FROM \"{Schema}\".fraud_event WHERE customer_id = @customer)", conn))
            {
                rules.Parameters.AddWithValue("customer", _customerId);
                rules.ExecuteNonQuery();
            }

            using (var events = new NpgsqlCommand($"DELETE FROM \"{Schema}\".fraud_event WHERE customer_id = @customer", conn))
            {
                events.Parameters.AddWithValue("customer", _customerId);
                events.ExecuteNonQuery();
            }

            using (var dlt = new NpgsqlCommand($"DELETE FROM \"{Schema}\".dlt_kafka WHERE topic_name = @topic", conn))
            {
                dlt.Parameters.AddWithValue("topic", _topic);
                dlt.ExecuteNonQuery();
            }
        }

        // ---------- Save ----------

        [Fact]
        public async Task SaveFraudEvaluationAsync_PersistsEventAndRuleResults()
        {
            // Arrange
            var record = BuildRecord(
                flagged: true,
                score: 85m,
                reason: "HIGH_AMOUNT, FOREIGN_CNP",
                rules:
                [
                    Rule("HIGH_AMOUNT", "High amount", triggered: true, score: 40m),
                    Rule("FOREIGN_CNP", "Foreign card-not-present", triggered: true, score: 45m)
                ]);

            // Act
            var id = await _repository.SaveFraudEvaluationAsync(record);

            // Assert
            id.Should().BeGreaterThan(0);

            var ruleResults = (await _repository.GetRuleResultsForEventAsync(id)).ToList();
            ruleResults.Should().HaveCount(2);
            ruleResults.Select(r => r.RuleCode).Should().BeEquivalentTo("HIGH_AMOUNT", "FOREIGN_CNP");
            ruleResults.Should().OnlyContain(r => r.IsTriggered);

            var saved = (await _repository.QueryFraudEventsAsync(CustomerQuery(), false)).Single();
            saved.IsFlagged.Should().BeTrue();
            saved.FraudScore.Should().Be(85m);
            saved.FlaggedReason.Should().Be("HIGH_AMOUNT, FOREIGN_CNP");
            saved.Event.TransactionId.Should().Be(record.Event.TransactionId);
            saved.Event.Amount.Should().Be(record.Event.Amount);
        }

        [Fact]
        public async Task SaveFraudEvaluationAsync_WithOptionalFieldsNull_Succeeds()
        {
            // Arrange: merchant, channel, country, reason and rule description are all optional
            var record = BuildRecord(
                flagged: false,
                score: 0m,
                reason: null,
                merchant: null,
                channel: null,
                country: null,
                rules: [Rule("ROUND_AMOUNT", null, triggered: false, score: 0m)]);

            // Act
            var id = await _repository.SaveFraudEvaluationAsync(record);

            // Assert
            id.Should().BeGreaterThan(0);

            // A NULL rule_description is read back as an empty string
            var ruleResults = (await _repository.GetRuleResultsForEventAsync(id)).ToList();
            ruleResults.Single().RuleDescription.Should().BeEmpty();

            var saved = (await _repository.QueryFraudEventsAsync(CustomerQuery(), false)).Single();
            saved.Event.MerchantName.Should().BeNull();
            saved.Event.Channel.Should().BeNull();
            saved.Event.CountryCode.Should().BeNull();
            saved.FlaggedReason.Should().BeNull();
        }

        [Fact]
        public async Task SaveFraudEvaluationAsync_WhenSchemaMissing_ThrowsRepositoryException()
        {
            // Arrange: a schema that does not exist makes the stored procedure call fail
            var broken = CreateRepository("schema_that_does_not_exist");
            var record = BuildRecord(flagged: false, score: 0m, reason: null, rules: []);

            // Act
            var act = () => broken.SaveFraudEvaluationAsync(record);

            // Assert
            await act.Should().ThrowAsync<FraudRepositoryException>();
        }

        [Fact]
        public async Task SaveFraudEvaluationAsync_WithNullStringFields_StoresEmptyStrings()
        {
            // Arrange: the DTO string properties are non-nullable, but a caller can still pass null
            var record = BuildRecord(flagged: false, score: 0m, reason: null, rules: []);
            record.Event.KafkaTopic = null!;
            record.Event.AccountId = null!;
            record.Event.Currency = null!;
            record.Event.TransactionType = null!;
            record.Event.CustomerId = null!;

            // Act
            var id = await _repository.SaveFraudEvaluationAsync(record);

            try
            {
                // Assert: each null is stored as an empty string
                using var conn = new NpgsqlConnection(ConnectionString);
                conn.Open();
                using var cmd = new NpgsqlCommand(
                    $"SELECT kafka_topic, customer_id, account_id, currency, transaction_type FROM \"{Schema}\".fraud_event WHERE id = @id",
                    conn);
                cmd.Parameters.AddWithValue("id", id);
                using var reader = cmd.ExecuteReader();
                reader.Read().Should().BeTrue();
                reader.GetString(0).Should().BeEmpty();
                reader.GetString(1).Should().BeEmpty();
                reader.GetString(2).Should().BeEmpty();
                reader.GetString(3).Should().BeEmpty();
                reader.GetString(4).Should().BeEmpty();
            }
            finally
            {
                // The customer ID is empty, so remove the row by its ID rather than by customer
                using var conn = new NpgsqlConnection(ConnectionString);
                conn.Open();
                using var cleanup = new NpgsqlCommand($"DELETE FROM \"{Schema}\".fraud_event WHERE id = @id", conn);
                cleanup.Parameters.AddWithValue("id", id);
                cleanup.ExecuteNonQuery();
            }
        }

        [Fact]
        public async Task SaveFraudEvaluationAsync_WithNullEvent_ThrowsRepositoryException()
        {
            // Arrange: the outcome is present but its transaction is null, so the error message must cope without it
            var record = BuildRecord(flagged: false, score: 0m, reason: null, rules: []);
            record.Event = null!;

            // Act
            var act = () => _repository.SaveFraudEvaluationAsync(record);

            // Assert
            await act.Should().ThrowAsync<FraudRepositoryException>();
        }

        [Fact]
        public async Task SaveFraudEvaluationAsync_WithNullRecord_ThrowsRepositoryException()
        {
            // Act: a null record fails inside the transaction, so it must be rolled back and reported
            var act = () => _repository.SaveFraudEvaluationAsync(null!);

            // Assert
            await act.Should().ThrowAsync<FraudRepositoryException>();
        }

        // ---------- Query ----------

        [Fact]
        public async Task QueryFraudEventsAsync_FilterByFlaggedOnly_ReturnsOnlyFlagged()
        {
            // Arrange
            await _repository.SaveFraudEvaluationAsync(BuildRecord(flagged: true, score: 60m, reason: "X", rules: []));
            await _repository.SaveFraudEvaluationAsync(BuildRecord(flagged: false, score: 5m, reason: null, rules: []));

            // Act
            var flaggedOnly = (await _repository.QueryFraudEventsAsync(
                new FraudQueryDto { CustomerId = _customerId, IsFlaggedOnly = true }, false)).ToList();

            // Assert
            flaggedOnly.Should().HaveCount(1);
            flaggedOnly[0].IsFlagged.Should().BeTrue();
        }

        [Fact]
        public async Task QueryFlaggedOnlyFraudEventsAsync_ReturnsOnlyFlagged()
        {
            // Arrange
            await _repository.SaveFraudEvaluationAsync(BuildRecord(flagged: true, score: 60m, reason: "X", rules: []));
            await _repository.SaveFraudEvaluationAsync(BuildRecord(flagged: false, score: 5m, reason: null, rules: []));

            // Act
            var results = (await _repository.QueryFlaggedOnlyFraudEventsAsync(CustomerQuery())).ToList();

            // Assert
            results.Should().HaveCount(1);
            results.Single().IsFlagged.Should().BeTrue();
        }

        [Fact]
        public async Task QueryFraudEventsAsync_FilterByTransactionTypeAndMinScore_ReturnsMatchingOnly()
        {
            // Arrange
            await _repository.SaveFraudEvaluationAsync(BuildRecord(flagged: true, score: 70m, reason: "A", transactionType: "CNP", rules: []));
            await _repository.SaveFraudEvaluationAsync(BuildRecord(flagged: true, score: 20m, reason: "B", transactionType: "CNP", rules: []));
            await _repository.SaveFraudEvaluationAsync(BuildRecord(flagged: true, score: 90m, reason: "C", transactionType: "POS", rules: []));

            // Act
            var results = (await _repository.QueryFraudEventsAsync(new FraudQueryDto
            {
                CustomerId = _customerId,
                TransactionType = "CNP",
                MinFraudScore = 50m
            }, false)).ToList();

            // Assert
            results.Should().HaveCount(1);
            results.Single().FraudScore.Should().Be(70m);
        }

        [Fact]
        public async Task QueryFraudEventsAsync_WithDateRange_ReturnsEventsInsideRange()
        {
            // Arrange: the transaction time is set by the builder, so use a wide window that covers it
            var record = BuildRecord(flagged: false, score: 0m, reason: null, rules: []);
            await _repository.SaveFraudEvaluationAsync(record);

            // Act
            var results = (await _repository.QueryFraudEventsAsync(new FraudQueryDto
            {
                CustomerId = _customerId,
                DateFrom = "2000-01-01 00:00:00",
                DateTo = "2100-01-01 00:00:00"
            }, false)).ToList();

            // Assert
            results.Should().HaveCount(1);
        }

        [Fact]
        public async Task QueryFraudEventsAsync_Paging_ReturnsDifferentPages()
        {
            // Arrange
            await _repository.SaveFraudEvaluationAsync(BuildRecord(flagged: false, score: 1m, reason: null, rules: []));
            await _repository.SaveFraudEvaluationAsync(BuildRecord(flagged: false, score: 2m, reason: null, rules: []));

            // Act
            var page1 = (await _repository.QueryFraudEventsAsync(
                new FraudQueryDto { CustomerId = _customerId, Page = 1, PageSize = 1 }, false)).ToList();
            var page2 = (await _repository.QueryFraudEventsAsync(
                new FraudQueryDto { CustomerId = _customerId, Page = 2, PageSize = 1 }, false)).ToList();

            // Assert
            page1.Should().HaveCount(1);
            page2.Should().HaveCount(1);
            page2[0].Event.TransactionId.Should().NotBe(page1[0].Event.TransactionId);
        }

        [Fact]
        public async Task QueryFraudEventsAsync_OutOfRangePageSize_IsClampedAndSucceeds()
        {
            // Arrange
            await _repository.SaveFraudEvaluationAsync(BuildRecord(flagged: false, score: 1m, reason: null, rules: []));

            // Act: page size 0 is clamped to 1 and page 0 is treated as page 1
            var results = (await _repository.QueryFraudEventsAsync(
                new FraudQueryDto { CustomerId = _customerId, Page = 0, PageSize = 0 }, false)).ToList();

            // Assert
            results.Should().HaveCount(1);
        }

        [Fact]
        public async Task QueryFlaggedOnlyFraudEventsAsync_WhenSchemaMissing_Throws()
        {
            // Arrange
            var broken = CreateRepository("schema_that_does_not_exist");

            // Act
            var act = () => broken.QueryFlaggedOnlyFraudEventsAsync(CustomerQuery());

            // Assert
            await act.Should().ThrowAsync<Exception>();
        }

        [Fact]
        public async Task QueryFraudEventsAsync_WhenSchemaMissing_Throws()
        {
            // Arrange
            var broken = CreateRepository("schema_that_does_not_exist");

            // Act
            var act = () => broken.QueryFraudEventsAsync(CustomerQuery(), false);

            // Assert
            await act.Should().ThrowAsync<Exception>();
        }

        // ---------- Rule results ----------

        [Fact]
        public async Task GetRuleResultsForEventAsync_UnknownEvent_ReturnsEmpty()
        {
            // Act
            var results = await _repository.GetRuleResultsForEventAsync(-1);

            // Assert
            results.Should().BeEmpty();
        }

        [Fact]
        public async Task GetRuleResultsForEventAsync_WhenSchemaMissing_Throws()
        {
            // Arrange
            var broken = CreateRepository("schema_that_does_not_exist");

            // Act
            var act = () => broken.GetRuleResultsForEventAsync(1);

            // Assert
            await act.Should().ThrowAsync<Exception>();
        }

        // ---------- Dead-letter ----------

        [Fact]
        public async Task SaveDBDltErrorAsync_InsertsRowAndTruncatesLongError()
        {
            // Arrange
            var longError = new string('e', 2500);

            // Act
            await _repository.SaveDBDltErrorAsync(_topic, "{\"payload\":1}", longError);

            // Assert
            using var conn = new NpgsqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new NpgsqlCommand(
                $"SELECT error FROM \"{Schema}\".dlt_kafka WHERE topic_name = @topic", conn);
            cmd.Parameters.AddWithValue("topic", _topic);
            var stored = (string?)cmd.ExecuteScalar();

            stored.Should().NotBeNull();
            stored!.Length.Should().Be(2000);
        }

        [Fact]
        public async Task SaveDBDltErrorAsync_WhenSchemaMissing_Throws()
        {
            // Arrange
            var broken = CreateRepository("schema_that_does_not_exist");

            // Act
            var act = () => broken.SaveDBDltErrorAsync(_topic, "{}", "boom");

            // Assert
            await act.Should().ThrowAsync<Exception>();
        }

        // ---------- Helpers ----------

        private static FraudRepository CreateRepository(string schema)
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:PostgreSQL"] = ConnectionString,
                    ["Database:DBSchema"] = schema
                })
                .Build();

            return new FraudRepository(configuration, NullLogger<FraudRepository>.Instance);
        }

        private FraudQueryDto CustomerQuery() => new() { CustomerId = _customerId };

        private static FraudRuleSetRecord Rule(string code, string? description, bool triggered, decimal score) => new()
        {
            RuleCode = code,
            RuleDescription = description!,
            IsTriggered = triggered,
            ScoreContribution = score
        };

        private FraudEventRecord BuildRecord(
            bool flagged,
            decimal score,
            string? reason,
            FraudRuleSetRecord[]? rules = null,
            string transactionType = "POS",
            string? merchant = "Test Merchant",
            string? channel = "ONLINE",
            string? country = "ZA")
        {
            var transaction = new TransactionEventBuilder()
                .WithKafkaTopic(_topic)
                .WithTransactionId(Guid.NewGuid())
                .WithCustomerId(_customerId)
                .WithAccountId("acc-it")
                .WithAmount(1500.50m)
                .WithCurrency("ZAR")
                .WithMerchantName(merchant)
                .WithMerchantCategory(merchant is null ? null : "RETAIL")
                .WithTransactionType(transactionType)
                .WithChannel(channel)
                .WithCountryCode(country)
                .Build();

            return new FraudEventRecord
            {
                Event = transaction,
                IsFlagged = flagged,
                FraudScore = score,
                FlaggedReason = reason,
                RuleResults = (rules ?? Array.Empty<FraudRuleSetRecord>()).ToList()
            };
        }
    }
}
