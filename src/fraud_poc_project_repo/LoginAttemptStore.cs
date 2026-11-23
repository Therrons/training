using fraud_poc_project_buss.Interfaces;
using fraud_poc_project_buss.Models;
using Microsoft.Extensions.Configuration;
using Npgsql;
using NpgsqlTypes;
using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace fraud_poc_project_repo
{
    // Keeps login lockout state in the login_attempt table, so every instance sees the same counts.
    // Keys are hashed before they are stored. Concurrent failures for one key are serialised with a row lock.
    public class LoginAttemptStore : ILoginAttemptStore
    {
        private readonly string _connectionString;
        private readonly string _quotedSchema;

        public LoginAttemptStore(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("PostgreSQL")
                ?? throw new InvalidOperationException("ConnectionStrings:PostgreSQL is not configured.");
            _quotedSchema = SchemaName.Quote(SchemaName.Validate(configuration["Database:DBSchema"] ?? "fr"));
        }

        public async Task<LoginAttemptState?> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var cmd = new NpgsqlCommand(
                $"SELECT failure_count, window_start, locked_until FROM {_quotedSchema}.login_attempt WHERE attempt_key = @key", conn);
            cmd.Parameters.AddWithValue("key", HashKey(key));

            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? ReadState(reader) : null;
        }

        public async Task<LoginAttemptState> RecordFailureAsync(string key, DateTimeOffset now, LoginAttemptPolicy policy,
            CancellationToken cancellationToken = default)
        {
            var hashedKey = HashKey(key);

            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            // Make sure a row exists, then lock it. Parallel failures for the same key queue behind this lock,
            // so none of them is lost and the threshold is counted exactly.
            await using (var insert = new NpgsqlCommand(
                $"INSERT INTO {_quotedSchema}.login_attempt (attempt_key, failure_count, window_start) " +
                "VALUES (@key, 0, @now) ON CONFLICT (attempt_key) DO NOTHING", conn, tx))
            {
                insert.Parameters.AddWithValue("key", hashedKey);
                insert.Parameters.AddWithValue("now", now);
                await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            LoginAttemptState current;
            await using (var select = new NpgsqlCommand(
                $"SELECT failure_count, window_start, locked_until FROM {_quotedSchema}.login_attempt " +
                "WHERE attempt_key = @key FOR UPDATE", conn, tx))
            {
                select.Parameters.AddWithValue("key", hashedKey);
                await using var reader = await select.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    throw new InvalidOperationException("login_attempt row was not found after insert.");

                current = ReadState(reader);
            }

            var next = LoginAttemptRules.ApplyFailure(current, now, policy);

            await using (var update = new NpgsqlCommand(
                $"UPDATE {_quotedSchema}.login_attempt SET failure_count = @failures, window_start = @windowStart, " +
                "locked_until = @lockedUntil WHERE attempt_key = @key", conn, tx))
            {
                update.Parameters.AddWithValue("failures", next.Failures);
                update.Parameters.AddWithValue("windowStart", next.WindowStart);
                update.Parameters.Add(new NpgsqlParameter
                {
                    ParameterName = "lockedUntil",
                    NpgsqlDbType = NpgsqlDbType.TimestampTz,
                    Value = (object?)next.LockedUntil ?? DBNull.Value
                });
                update.Parameters.AddWithValue("key", hashedKey);
                await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return next;
        }

        public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var cmd = new NpgsqlCommand(
                $"DELETE FROM {_quotedSchema}.login_attempt WHERE attempt_key = @key", conn);
            cmd.Parameters.AddWithValue("key", HashKey(key));
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private static LoginAttemptState ReadState(NpgsqlDataReader reader)
        {
            var failures = reader.GetInt32(0);
            var windowStart = reader.GetFieldValue<DateTimeOffset>(1);
            var lockedUntil = reader.IsDBNull(2) ? (DateTimeOffset?)null : reader.GetFieldValue<DateTimeOffset>(2);
            return new LoginAttemptState(failures, windowStart, lockedUntil);
        }

        // 64 hex characters, matching the attempt_key column
        private static string HashKey(string key) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();
    }
}
