namespace fraud_poc_project_buss.Dto
{
    // Extra tracking info attached to every Kafka event, so we can tell when a message
    // was published and match related messages together using the CorrelationId.

    public record EventMetadata
    {
        public DateTime PublishedAt { get; set; } = DateTime.UtcNow;
        public string Version { get; set; } = "1.0";
        public Guid CorrelationId { get; set; } = Guid.NewGuid();
    }

    public record TransactionEvent : EventMetadata
    {
        public long Id { get; set; }
        public string KafkaTopic { get; set; } = string.Empty;
        public Guid TransactionId { get; set; }
        public string CustomerId { get; set; } = string.Empty;
        public string AccountId { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "ZAR";
        public string? MerchantName { get; set; }
        public string? MerchantCategory { get; set; }
        public string TransactionType { get; set; } = string.Empty;
        public string? Channel { get; set; }
        public string? CountryCode { get; set; }
        public DateTime TransactionTime { get; set; }
    }

    public record FraudRuleSetRecord
    {
        public long FraudEventId { get; set; }
        public string RuleCode { get; set; } = string.Empty;
        public string RuleDescription { get; set; } = string.Empty;
        public bool IsTriggered { get; set; }
        public decimal ScoreContribution { get; set; }

        // Values behind the decision, such as the amount compared with the customer's average. Null when the rule has none.
        public string? Evidence { get; set; }
    }

    public record FraudEventRecord
    {
        public TransactionEvent Event { get; set; } = new();
        public List<FraudRuleSetRecord> RuleResults { get; set; } = new();
        public bool IsFlagged { get; set; }
        public decimal FraudScore { get; set; }
        public string? FlaggedReason { get; set; }

        // Hash of the rule settings that produced this outcome
        public string? RulesConfigHash { get; set; }
    }
}
