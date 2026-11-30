using fraud_poc_project.Services;
using fraud_poc_project_buss.Interfaces;

namespace fraud_poc_project.Interfaces
{
    /// <summary>
    /// Records and reports fraud detection metrics.
    /// </summary>
    public interface IMetricsService : IAuthenticationMetrics
    {
        /// <summary>
        /// Records a processed transaction, its fraud score and processing time.
        /// </summary>
        void RecordTransactionProcessed(bool isFlagged, decimal fraudScore, long elapsedMilliseconds);
        /// <summary>
        /// Records the execution of a fraud rule and whether it was triggered.
        /// </summary>
        void RecordRuleExecution(string ruleCode, bool triggered, long elapsedMilliseconds);
        /// <summary>
        /// Records the duration of a database operation.
        /// </summary>
        void RecordDatabaseOperation(string operationType, long elapsedMilliseconds);
        /// <summary>
        /// Records the duration of a Kafka operation.
        /// </summary>
        void RecordKafkaEvent(string eventType, long elapsedMilliseconds);

        /// <summary>
        /// Returns a snapshot of all current metrics.
        /// </summary>
        MetricsSnapshot GetSnapshot();
        /// <summary>
        /// Clears all recorded metrics.
        /// </summary>
        void Reset();
    }
}
