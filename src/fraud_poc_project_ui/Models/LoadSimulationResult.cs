namespace fraud_poc_project.Models
{
    /// <summary>Result of a load simulation run: messages requested, produced and failed, and the topic used.</summary>
    public class LoadSimulationResult
    {
        /// <summary>The number of messages requested.</summary>
        public int Requested { get; init; }
        /// <summary>The number of messages produced successfully.</summary>
        public int Produced { get; init; }
        /// <summary>The number of messages that failed to produce.</summary>
        public int Failed { get; init; }
        /// <summary>The Kafka topic the messages were sent to.</summary>
        public string Topic { get; init; } = string.Empty;
    }
}
