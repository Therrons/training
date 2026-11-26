using FluentAssertions;
using fraud_poc_project.Interfaces;
using fraud_poc_project.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Moq;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Xunit;

namespace fraud_poc_project.Tests.Services
{
    public class JwtServiceTests
    {
        private const string Secret = "unit-test-secret-key-that-is-long-enough-32b";

        private static IConfiguration Configuration(string? secret = Secret, string? expirationMinutes = null)
        {
            var values = new Dictionary<string, string?>
            {
                ["JwtSettings:Issuer"] = "fraud-poc-api",
                ["JwtSettings:Audience"] = "fraud-poc-api-client"
            };
            if (secret != null) values["JwtSettings:Secret"] = secret;
            if (expirationMinutes != null) values["JwtSettings:ExpirationMinutes"] = expirationMinutes;

            return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        }

        private static Mock<IAuthenticationService> Authentication(bool validCredentials)
        {
            var mock = new Mock<IAuthenticationService>();
            mock.Setup(a => a.ValidateCredentials(It.IsAny<string>(), It.IsAny<string>())).Returns(validCredentials);
            return mock;
        }

        private static JwtService Create(IConfiguration configuration, IAuthenticationService authentication) =>
            new(configuration, authentication, NullLogger<JwtService>.Instance);

        // The role claim is written under its JWT name "role", not the ClaimTypes.Role URI
        private const string RoleClaim = "role";

        private static JwtSecurityToken ReadToken(string token) => new JwtSecurityTokenHandler().ReadJwtToken(token);

        [Fact]
        public void Constructor_WithoutSecret_Throws()
        {
            var act = () => Create(Configuration(secret: null), Authentication(true).Object);

            act.Should().Throw<InvalidOperationException>().WithMessage("*JWT Secret not configured*");
        }

        [Fact]
        public void Constructor_ReadsExpirationFromConfiguration()
        {
            var service = Create(Configuration(expirationMinutes: "15"), Authentication(true).Object);

            service.ExpirationMinutes.Should().Be(15);
        }

        [Fact]
        public void Constructor_WithoutExpiration_DefaultsToSixtyMinutes()
        {
            var service = Create(Configuration(), Authentication(true).Object);

            service.ExpirationMinutes.Should().Be(60);
        }

        [Fact]
        public void GenerateToken_InvalidCredentials_ReturnsNull()
        {
            var service = Create(Configuration(), Authentication(false).Object);

            service.GenerateToken("fraud-analyst", "wrong").Should().BeNull();
        }

        [Fact]
        public void GenerateToken_ValidCredentials_GivesTheAnalystRole()
        {
            var service = Create(Configuration(), Authentication(true).Object);

            var result = service.GenerateToken("fraud-analyst", "pw");

            result.Should().NotBeNull();
            ReadToken(result!.Value.token).Claims
                .Where(c => c.Type == RoleClaim).Select(c => c.Value)
                .Should().Equal("Analyst");
        }

        [Fact]
        public void GenerateToken_ReturnsAVerifiableTokenWithTheUserAndIssuer()
        {
            var service = Create(Configuration(), Authentication(true).Object);

            var result = service.GenerateToken("fraud-analyst", "pw");

            var token = result!.Value.token;
            var parameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = "fraud-poc-api",
                ValidateAudience = true,
                ValidAudience = "fraud-poc-api-client",
                ValidateLifetime = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Secret))
            };

            var principal = new JwtSecurityTokenHandler().ValidateToken(token, parameters, out _);

            principal.FindFirst(ClaimTypes.Name)!.Value.Should().Be("fraud-analyst");
        }

        [Fact]
        public void GenerateToken_TokenExpiresAfterTheConfiguredMinutes()
        {
            var service = Create(Configuration(expirationMinutes: "30"), Authentication(true).Object);

            var result = service.GenerateToken("fraud-analyst", "pw");

            var lifetime = ReadToken(result!.Value.token).ValidTo - ReadToken(result.Value.token).ValidFrom;
            lifetime.Should().BeCloseTo(TimeSpan.FromMinutes(30), TimeSpan.FromSeconds(5));
        }
    }
}
