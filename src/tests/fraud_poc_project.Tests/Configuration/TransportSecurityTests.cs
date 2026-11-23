using Confluent.Kafka;
using FluentAssertions;
using fraud_poc_project.Configuration;
using Xunit;

namespace fraud_poc_project.Tests.Configuration
{
    public class TransportSecurityTests
    {
        [Theory]
        [InlineData("RELEASE", true)]
        [InlineData("release", true)]
        [InlineData("Production", true)]
        [InlineData("LOC", false)]
        [InlineData("Test", false)]
        [InlineData(null, false)]
        public void IsRelease_RecognisesTheReleaseEnvironments(string? name, bool expected)
        {
            TransportSecurity.IsRelease(name).Should().Be(expected);
        }

        [Theory]
        [InlineData("Require", false)]
        [InlineData("VerifyCA", false)]
        [InlineData("VerifyFull", false)]
        public void ValidateDatabase_ReleaseWithVerifiedTls_IsAccepted(string sslMode, bool trust)
        {
            var act = () => TransportSecurity.ValidateDatabase(isRelease: true, sslMode, trust);

            act.Should().NotThrow();
        }

        [Theory]
        [InlineData("Disable")]
        [InlineData("Prefer")]
        [InlineData("Allow")]
        public void ValidateDatabase_ReleaseWithoutRequiredTls_Throws(string sslMode)
        {
            var act = () => TransportSecurity.ValidateDatabase(isRelease: true, sslMode, trustServerCertificate: false);

            act.Should().Throw<InvalidOperationException>().WithMessage("*Database:SslMode*");
        }

        [Fact]
        public void ValidateDatabase_ReleaseTrustingAnyCertificate_Throws()
        {
            var act = () => TransportSecurity.ValidateDatabase(isRelease: true, "Require", trustServerCertificate: true);

            act.Should().Throw<InvalidOperationException>().WithMessage("*TrustServerCertificate*");
        }

        [Fact]
        public void ValidateDatabase_OutsideRelease_AnySettingIsAccepted()
        {
            var act = () => TransportSecurity.ValidateDatabase(isRelease: false, "Disable", trustServerCertificate: true);

            act.Should().NotThrow();
        }

        [Theory]
        [InlineData(SecurityProtocol.SaslSsl)]
        [InlineData(SecurityProtocol.Ssl)]
        public void ValidateKafka_ReleaseWithTlsAndCredentials_IsAccepted(SecurityProtocol protocol)
        {
            var act = () => TransportSecurity.ValidateKafka(isRelease: true, protocol, "kafka-service");

            act.Should().NotThrow();
        }

        [Theory]
        [InlineData(SecurityProtocol.Plaintext)]
        [InlineData(SecurityProtocol.SaslPlaintext)]
        public void ValidateKafka_ReleaseWithoutTls_Throws(SecurityProtocol protocol)
        {
            var act = () => TransportSecurity.ValidateKafka(isRelease: true, protocol, "kafka-service");

            act.Should().Throw<InvalidOperationException>().WithMessage("*SecurityProtocol*");
        }

        [Fact]
        public void ValidateKafka_ReleaseWithoutUserName_Throws()
        {
            var act = () => TransportSecurity.ValidateKafka(isRelease: true, SecurityProtocol.SaslSsl, " ");

            act.Should().Throw<InvalidOperationException>().WithMessage("*kafka_user*");
        }

        [Fact]
        public void ValidateStartupDdl_ReleaseWithCreateOnStartup_Throws()
        {
            var act = () => TransportSecurity.ValidateStartupDdl(isRelease: true, createDatabaseOnStartup: true);

            act.Should().Throw<InvalidOperationException>().WithMessage("*CreateDatabaseOnStartup*");
        }

        [Fact]
        public void ValidateStartupDdl_ReleaseWithoutCreateOnStartup_IsAccepted()
        {
            var act = () => TransportSecurity.ValidateStartupDdl(isRelease: true, createDatabaseOnStartup: false);

            act.Should().NotThrow();
        }

        [Fact]
        public void ValidateStartupDdl_OutsideRelease_IsAllowed()
        {
            var act = () => TransportSecurity.ValidateStartupDdl(isRelease: false, createDatabaseOnStartup: true);

            act.Should().NotThrow();
        }

        [Fact]
        public void ValidateAllowedHosts_Release_ReturnsTheListedHosts()
        {
            TransportSecurity.ValidateAllowedHosts(isRelease: true, "api.internal; fraud.internal")
                .Should().Equal("api.internal", "fraud.internal");
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("*")]
        [InlineData("api.internal;*")]
        public void ValidateAllowedHosts_ReleaseWithoutSpecificHosts_Throws(string? hosts)
        {
            var act = () => TransportSecurity.ValidateAllowedHosts(isRelease: true, hosts);

            act.Should().Throw<InvalidOperationException>().WithMessage("*AllowedHosts*");
        }

        [Fact]
        public void ValidateAllowedHosts_OutsideRelease_DefaultsToAnyHost()
        {
            TransportSecurity.ValidateAllowedHosts(isRelease: false, null).Should().Equal("*");
        }

        [Fact]
        public void IsSwaggerEnabled_NotInRelease()
        {
            TransportSecurity.IsSwaggerEnabled(isRelease: true).Should().BeFalse();
            TransportSecurity.IsSwaggerEnabled(isRelease: false).Should().BeTrue();
        }

        [Fact]
        public void ValidateKafka_OutsideRelease_PlaintextIsAccepted()
        {
            var act = () => TransportSecurity.ValidateKafka(isRelease: false, SecurityProtocol.Plaintext, null);

            act.Should().NotThrow();
        }
    }
}
