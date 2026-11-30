using Microsoft.Extensions.Configuration;
using Confluent.Kafka;
using System;

namespace fraud_poc_project.Configuration
{
    /// <summary>
    /// Refuses to start a RELEASE build with weak transport security.
    /// Outside RELEASE the checks are not applied, so local development keeps working without TLS.
    /// </summary>
    public static class TransportSecurity
    {
        /// <summary>
        /// Environment name that identifies a release build.
        /// </summary>
        public const string ReleaseEnvironmentName = "RELEASE";

        /// <summary>
        /// Returns true when the environment name is RELEASE or Production.
        /// </summary>
        public static bool IsRelease(string? environmentName) =>
            string.Equals(environmentName, ReleaseEnvironmentName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(environmentName, "Production", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Database: TLS must be required, and the server certificate must be checked.
        /// </summary>
        public static void ValidateDatabase(bool isRelease, string sslMode, bool trustServerCertificate)
        {
            if (!isRelease) return;

            if (sslMode is not ("Require" or "VerifyCA" or "VerifyFull"))
                throw new InvalidOperationException(
                    $"Database:SslMode must be Require, VerifyCA or VerifyFull in RELEASE (currently '{sslMode}').");

            if (trustServerCertificate)
                throw new InvalidOperationException(
                    "Database:TrustServerCertificate must be false in RELEASE so the database certificate is verified.");
        }

        /// <summary>
        /// Schema scripts drop and recreate objects, so they must never run on every start of a release build.
        /// </summary>
        public static void ValidateStartupDdl(bool isRelease, bool createDatabaseOnStartup)
        {
            if (isRelease && createDatabaseOnStartup)
                throw new InvalidOperationException(
                    "Database:CreateDatabaseOnStartup must be false in RELEASE. Apply schema changes through a controlled migration instead.");
        }

        /// <summary>
        /// Host filtering: a release build must list the host names it serves, not accept any host.
        /// </summary>
        public static string[] ValidateAllowedHosts(bool isRelease, string? allowedHosts)
        {
            var hosts = (allowedHosts ?? string.Empty)
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (!isRelease)
                return hosts.Length == 0 ? new[] { "*" } : hosts;

            if (hosts.Length == 0 || hosts.Contains("*"))
                throw new InvalidOperationException(
                    "AllowedHosts must list the host names served by the API in RELEASE, and must not be '*'.");

            return hosts;
        }

        /// <summary>
        /// Swagger exposes the full API description, so it is not served in a release build.
        /// </summary>
        public static bool IsSwaggerEnabled(bool isRelease) => !isRelease;

        /// <summary>
        /// Kafka: the broker connection must use TLS, and SASL credentials must be supplied.
        /// </summary>
        public static void ValidateKafka(bool isRelease, SecurityProtocol protocol, string? saslUserName)
        {
            if (!isRelease) return;

            if (protocol is not (SecurityProtocol.SaslSsl or SecurityProtocol.Ssl))
                throw new InvalidOperationException(
                    $"KafkaSettings:BrokerSettings:SecurityProtocol must be SaslSsl or Ssl in RELEASE (currently '{protocol}').");

            if (string.IsNullOrWhiteSpace(saslUserName))
                throw new InvalidOperationException("kafka_user must be supplied in RELEASE.");
        }
    }
}
