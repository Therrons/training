namespace fraud_poc_project_buss.Interfaces
{
    // Tracks failed logins per key (username and client address) so repeated guessing can be stopped.
    public interface ILoginAttemptTracker
    {
        // Returns when the lock ends, or null when the key is not locked.
        Task<DateTimeOffset?> LockedUntilAsync(string key);

        Task RecordFailureAsync(string key);

        Task RecordSuccessAsync(string key);
    }
}
