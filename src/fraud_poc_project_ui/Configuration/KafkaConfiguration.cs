using System.Diagnostics.CodeAnalysis;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using fraud_poc_project.Settings;
using fraud_poc_project_buss.Helper;
using fraud_poc_project_buss.Models.Kafka;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OptionsModels.KafkaOptions;
using System;
using System.Collections.Generic;
using System.Linq;

namespace fraud_poc_project.Configuration
{
    // Setup Consumer events
    /// <summary>Registers the Kafka settings and the broker health check, and creates any missing topics.</summary>
    [ExcludeFromCodeCoverage]
    public static class KafkaConfiguration
    {
        /// <summary>Loads the Kafka broker, producer, consumer and admin settings, applies the SASL credentials from environment variables, validates them and registers them.</summary>
        public static IServiceCollection AddKafkaConfigurations(
            this IServiceCollection services,
            IConfiguration configuration,
            Environment_Variables environment_Variables,
            bool isRelease)
        {
            // Load the Kafka broker settings from config, and override the username/password with the values from environment variables.
            var kafkaBrokerSettingsSection = configuration.GetSection("KafkaSettings:BrokerSettings").Get<FraudKafkaBrokerSettings>();
            if (kafkaBrokerSettingsSection == null)
                throw new InvalidOperationException("Kafka broker settings are not configured.");
            else
            {
                kafkaBrokerSettingsSection.SaslUserName = environment_Variables.KAFKAUSER;
                kafkaBrokerSettingsSection.SaslPassword = environment_Variables.KAFKAPASSWORD;

                TransportSecurity.ValidateKafka(isRelease, kafkaBrokerSettingsSection.SecurityProtocol, kafkaBrokerSettingsSection.SaslUserName);

                ExtensionsHelper.ValidateOptions(kafkaBrokerSettingsSection);
                services.AddSingleton<IOptions<FraudKafkaBrokerSettings>>(Options.Create(kafkaBrokerSettingsSection));
            }

            // Load the Kafka producer and consumer settings from config, and validate them.    
            services.AddAndValidateOptions<FraudKafkaProducerSettings>("KafkaSettings:ProducerSettings");
            services.AddAndValidateOptions<FraudKafkaConsumerSettings>("KafkaSettings:ConsumerSettings");
            services.AddAndValidateOptions<KafkaAdminOptions>("KafkaAdminOptions");

            services.AddSingleton<KafkaBrokerHealthCheck>();

            return services;
        }

        // If auto-create-topics is turned on, this checks which Kafka topics we need
        // and creates any that don't already exist on the broker.
        /// <summary>Creates any configured Kafka topics that do not exist yet, when auto-create topics is turned off.</summary>
        public static void KafkaSetupTopics(this IServiceCollection services)
        {
            // Build a temporary service provider just so we can read the settings we
            // registered above - a normal DI container isn't available this early in startup.
            var serviceProvider = services.BuildServiceProvider();

            var brokerSettings = serviceProvider.GetRequiredService<IOptions<FraudKafkaBrokerSettings>>().Value;
            var kafkaAdminSettings = serviceProvider.GetRequiredService<IOptions<KafkaAdminOptions>>().Value;

            if (brokerSettings == null || kafkaAdminSettings == null)
                return;

            // Make sure the required settings were actually filled in before we try to use them.
            ExtensionsHelper.ValidateOptions(brokerSettings);
            ExtensionsHelper.ValidateOptions(kafkaAdminSettings);

            var noTopicsConfigured = kafkaAdminSettings.TopicOptions == null || !kafkaAdminSettings.TopicOptions.Any();

            // we use AllowAutoCreateTopics = false in the broker settings, so we need to create any topics that don't exist yet. If there are no topics configured, we don't need to do anything.
            if (brokerSettings.AllowAutoCreateTopics || noTopicsConfigured)
                return;

            AdminClientConfig adminConfig = brokerSettings.CreateAdminClientConfig();
            var adminClientBuilder = new AdminClientBuilder(adminConfig);
            CreateKafkaTopics(adminClientBuilder, kafkaAdminSettings);
        }

        // Compares the topics we need (from config) against the topics that already
        // exist on the Kafka broker, and creates only the ones that are missing.
        private static void CreateKafkaTopics(AdminClientBuilder adminClientBuilder, KafkaAdminOptions kafkaAdminSettings)
        {
            using var adminClient = adminClientBuilder.Build();

            var existingTopics = adminClient.GetMetadata(TimeSpan.FromSeconds(30))
                .Topics
                .Select(topic => topic.Topic)
                .ToList();

            var topicsToCreate = new List<TopicSpecification>();
            foreach (var topicOption in kafkaAdminSettings.TopicOptions)
            {
                if (existingTopics.Contains(topicOption.Topic))
                    continue; // already exists - nothing to do

                topicsToCreate.Add(new TopicSpecification
                {
                    Name = topicOption.Topic,
                    ReplicationFactor = topicOption.ReplicationFactor,
                    NumPartitions = topicOption.Partitions
                });
            }

            if (topicsToCreate.Count > 0)
            {
                adminClient.CreateTopicsAsync(topicsToCreate).GetAwaiter().GetResult();
            }
        }
    }
}
