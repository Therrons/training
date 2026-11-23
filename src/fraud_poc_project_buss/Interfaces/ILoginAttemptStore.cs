using fraud_poc_project_buss.Models;

namespace fraud_poc_project_buss.Interfaces
{
    // Persists lockout state where every API instance can see it.
    public interface ILoginAttemptStore
    {
        Task<LoginAttemptState?> GetAsync(string key, CancellationToken cancellationToken = default);

        // Applies one failure and returns the resulting state. Implementations must serialise concurrent
        // calls for the same key, otherwise parallel failures can be lost and the threshold missed.
        Task<LoginAttemptState> RecordFailureAsync(string key, DateTimeOffset now, LoginAttemptPolicy policy,
            CancellationToken cancellationToken = default);

        Task DeleteAsync(string key, CancellationToken cancellationToken = default);
    }
}
