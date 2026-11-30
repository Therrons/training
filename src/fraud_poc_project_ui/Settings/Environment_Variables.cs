using Microsoft.AspNetCore.Builder;
using System;

namespace fraud_poc_project.Settings
{
    // Reads database connection details as well as kafka settings from environment
    // variables (used when running in Docker/Kubernetes), falling back to values from appsettings.json
    /// <summary>Holds the database, Kafka and API credentials and connection details, read from environment variables or configuration.</summary>
    public class Environment_Variables
    {
        /// <summary>The database user name.</summary>
        public string DBUsername { get; private set; } = string.Empty;
        /// <summary>The database password.</summary>
        public string DBPassword { get; private set; } = string.Empty;
        /// <summary>The database host name.</summary>
        public string DBHost { get; private set; } = string.Empty;
        /// <summary>The database port.</summary>
        public string DBPort { get; private set; } = string.Empty;
        /// <summary>The database name.</summary>
        public string DBName { get; private set; } = string.Empty;
        /// <summary>The Kafka SASL user name.</summary>
        public string KAFKAUSER { get; private set; } = string.Empty;
        /// <summary>The Kafka SASL password.</summary>
        public string KAFKAPASSWORD { get; private set; } = string.Empty;
        /// <summary>The API user name.</summary>
        public string APIUSERNAME { get; private set; } = string.Empty;
        /// <summary>The API password.</summary>
        public string APIPASSWORD { get; private set; } = string.Empty;

        /// <summary>Loads the credentials from configuration in the loc environment or from environment variables otherwise, then loads the database host, port and name. Returns this instance.</summary>
        public Environment_Variables Get_Environment_Values(WebApplicationBuilder builder)
        {
            var envName = builder.Environment.EnvironmentName.Trim().ToLower();

            if (envName == "loc") // secrets are obtained from secrets.json when running locally
            {
                var configuration = builder.Configuration;

                DBUsername = configuration["db_username"] ?? "";
                DBPassword = configuration["db_password"] ?? "";
                KAFKAUSER = configuration["kafka_user"] ?? "";
                KAFKAPASSWORD = configuration["kafka_password"] ?? "";
                APIUSERNAME = configuration["api_username"] ?? "";
                APIPASSWORD = configuration["api_password"] ?? "";

                Environment.SetEnvironmentVariable("DB_USERNAME", DBUsername);
                Environment.SetEnvironmentVariable("DB_PASSWORD", DBPassword);
                Environment.SetEnvironmentVariable("KAFKA_USER", KAFKAUSER);
                Environment.SetEnvironmentVariable("KAFKA_PASSWORD", KAFKAPASSWORD);
                Environment.SetEnvironmentVariable("API_USERNAME", APIUSERNAME);
                Environment.SetEnvironmentVariable("API_PASSWORD", APIPASSWORD);
            }

            else // secrets are obtained from github secrets and variables
            {
                DBUsername = Environment.GetEnvironmentVariable("DB_USERNAME")??"";
                DBPassword = Environment.GetEnvironmentVariable("DB_PASSWORD")??"";
                KAFKAUSER = Environment.GetEnvironmentVariable("KAFKA_USER")??"";
                KAFKAPASSWORD = Environment.GetEnvironmentVariable("KAFKA_PASSWORD")??"";
                APIUSERNAME = Environment.GetEnvironmentVariable("API_USERNAME")??"";
                APIPASSWORD = Environment.GetEnvironmentVariable("API_PASSWORD")??""    ;
            }

            DBHost = Environment.GetEnvironmentVariable("DB_HOST")
                ?? builder.Configuration["Database:Host"]
                ?? "localhost";
            DBPort = Environment.GetEnvironmentVariable("DB_PORT")
                ?? builder.Configuration["Database:Port"]
                ?? "5432";
            DBName = Environment.GetEnvironmentVariable("DB_NAME")
                ?? builder.Configuration["Database:Name"]
                ?? "fraud_db";

            return this;
        }
    }
}
