using fraud_poc_project_buss.Models.Kafka;
using System.ComponentModel.DataAnnotations;

namespace fraud_poc_project_buss.Models.Settings
{
    public record KafkaSettings
    {
        [Required(ErrorMessage = "BrokerSettings cannot be empty - check settings in your config")]
        public FraudKafkaBrokerSettings BrokerSettings { get; set; } = null!; // Required: null when missing from config, so validation fails

        [Required(ErrorMessage = "ProducerSettings cannot be empty - check settings in your config")]
        public FraudKafkaProducerSettings ProducerSettings { get; set; } = null!;

        [Required(ErrorMessage = "ConsumerSettings cannot be empty - check settings in your config")]
        public FraudKafkaConsumerSettings ConsumerSettings { get; set; } = null!;
    }
}
