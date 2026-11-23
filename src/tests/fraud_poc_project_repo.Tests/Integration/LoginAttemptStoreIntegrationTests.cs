using FluentAssertions;
using fraud_poc_project_buss.Models;
using fraud_poc_project_repo;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace fraud_poc_project_repo.Tests.Integration
{
    // Runs the shared lockout store against a real Postgres database.
    // Connection: FRAUD_IT_CONNECTION environment variable, or the local development database by default.
    // Every test uses its own key, so the tests do not interfere with each other.
    [Trait("Category", "Integration")]
    public class LoginAttemptStoreIntegrationTests : IAsyncLifetime
    {
        private const string Schema = "fr";

        private static readonly string ConnectionString =
            Environment.GetEnvironmentVariable("FRAUD_IT_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=fraud_db;Username=postgres;Password=postgres;SSL Mode=Disable";

        private static readonly DateTimeOffset Now = new(2026, 11, 23, 9, 0, 0, TimeSpan.Zero);
        private static readonly LoginAttemptPolicy Policy =
            new(MaxFailedAttempts: 3, FailureWindow: TimeSpan.FromMinutes(10), LockoutDuration: TimeSpan.FromMinutes(5));

        private LoginAttemptStore _store = null!;

        public async Task InitializeAsync()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:PostgreSQL"] = ConnectionString,
                    ["Database:DBSchema"] = Schema
                })
                .Build();
            _store = new LoginAttemptStore(configuration);

            // Same definition as V1_0_8__login_attempts.sql, so the test runs against a database that has not
            // yet had that script applied.
            await using var conn = new NpgsqlConnection(ConnectionString);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($@"
                CREATE TABLE IF NOT EXISTS ""{Schema}"".login_attempt (
                    attempt_key varchar(64) NOT NULL PRIMARY KEY,
                    failure_count integer NOT NULL,
                    window_start timestamptz NOT NULL,
                    locked_until timestamptz NULL)", conn);
            await cmd.ExecuteNonQueryAsync();
        }

        public Task DisposeAsync() => Task.CompletedTask;

        private static string NewKey() => "it-" + Guid.NewGuid().ToString("N");

        [Fact]
        public async Task RecordFailure_PersistsTheCountAndWindow()
        {
            var key = NewKey();

            var recorded = await _store.RecordFailureAsync(key, Now, Policy);
            var read = await _store.GetAsync(key);

            recorded.Should().Be(new LoginAttemptState(1, Now, null));
            read.Should().Be(recorded);
        }

        [Fact]
        public async Task ReachingTheThreshold_PersistsTheLock()
        {
            var key = NewKey();

            for (var i = 0; i < Policy.MaxFailedAttempts; i++)
                await _store.RecordFailureAsync(key, Now, Policy);

            var read = await _store.GetAsync(key);
            read!.LockedUntil.Should().Be(Now.Add(Policy.LockoutDuration));
        }

        [Fact]
        public async Task ConcurrentFailures_AreAllCounted()
        {
            var key = NewKey();
            var generousPolicy = Policy with { MaxFailedAttempts = 100 };

            await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => _store.RecordFailureAsync(key, Now, generousPolicy)));

            var read = await _store.GetAsync(key);
            read!.Failures.Should().Be(10, "row locking must stop parallel failures from overwriting each other");
        }

        [Fact]
        public async Task Delete_RemovesTheState()
        {
            var key = NewKey();
            await _store.RecordFailureAsync(key, Now, Policy);

            await _store.DeleteAsync(key);

            (await _store.GetAsync(key)).Should().BeNull();
        }

        [Fact]
        public async Task Get_UnknownKey_ReturnsNull()
        {
            (await _store.GetAsync(NewKey())).Should().BeNull();
        }
    }
}
