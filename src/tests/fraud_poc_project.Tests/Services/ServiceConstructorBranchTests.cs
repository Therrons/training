using FluentAssertions;
using fraud_poc_project.Interfaces;
using fraud_poc_project.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace fraud_poc_project.Tests.Services
{
    /// <summary>
    /// Constructor branches of JwtService and AuthenticationService: missing required settings and defaults.
    /// </summary>
    public class ServiceConstructorBranchTests
    {
        private static IConfiguration Config(params (string key, string? value)[] values)
        {
            var dictionary = values.ToDictionary(v => v.key, v => v.value);
            return new ConfigurationBuilder().AddInMemoryCollection(dictionary).Build();
        }

        // ── JwtService ──────────────────────────────────────────────────────────────

        [Fact]
        public void JwtService_WithoutSecret_Throws()
        {
            var config = Config(("JwtSettings:Issuer", "issuer"));

            var act = () => new JwtService(config, new Mock<IAuthenticationService>().Object,
                new Mock<ILogger<JwtService>>().Object);

            act.Should().Throw<InvalidOperationException>().WithMessage("*JWT Secret*");
        }

        [Fact]
        public void JwtService_WithOnlySecret_UsesDefaultExpiration()
        {
            var config = Config(("JwtSettings:Secret", "local-dev-only-jwt-signing-key-0123456789"));

            var service = new JwtService(config, new Mock<IAuthenticationService>().Object,
                new Mock<ILogger<JwtService>>().Object);

            service.ExpirationMinutes.Should().Be(60);
        }

        [Fact]
        public void JwtService_WithConfiguredExpiration_UsesConfiguredValue()
        {
            var config = Config(
                ("JwtSettings:Secret", "local-dev-only-jwt-signing-key-0123456789"),
                ("JwtSettings:ExpirationMinutes", "90"));

            var service = new JwtService(config, new Mock<IAuthenticationService>().Object,
                new Mock<ILogger<JwtService>>().Object);

            service.ExpirationMinutes.Should().Be(90);
        }

        // ── AuthenticationService ───────────────────────────────────────────────────

        [Fact]
        public void AuthenticationService_WithoutApiUsername_Throws()
        {
            var config = Config(("API_PASSWORD", "SecurePass123!"));

            var act = () => new AuthenticationService(config, new Mock<ILogger<AuthenticationService>>().Object);

            act.Should().Throw<InvalidOperationException>().WithMessage("*API_USERNAME*");
        }

        [Fact]
        public void AuthenticationService_WithoutApiPassword_Throws()
        {
            var config = Config(("API_USERNAME", "1:fraud-analyst"));

            var act = () => new AuthenticationService(config, new Mock<ILogger<AuthenticationService>>().Object);

            act.Should().Throw<InvalidOperationException>().WithMessage("*API_PASSWORD*");
        }
    }
}
