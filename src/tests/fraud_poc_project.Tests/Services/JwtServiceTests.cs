using FluentAssertions;
using fraud_poc_project.Interfaces;
using fraud_poc_project.Services;
using fraud_poc_project_buss.Dto;
using fraud_poc_project_buss.Interfaces;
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

        // Builds a cache with one role and one login, as if loaded from the database
        private static async Task<ReferenceDataCache> DatabaseCache(string username, int loginRoleId, string roleName = "Admin")
        {
            var repository = new Mock<IFraudRepository>();
            repository.Setup(r => r.GetRoleResultsAsync()).ReturnsAsync(new List<Roles>
            {
                new() { RoleId = 1, RoleName = roleName }
            });
            repository.Setup(r => r.GetUsersResultsAsync()).ReturnsAsync(new List<Logins>
            {
                new() { UserserName = username, PassWord = "hash", RoleId = loginRoleId }
            });

            var cache = new ReferenceDataCache(NullLogger<ReferenceDataCache>.Instance);
            await cache.LoadAsync(repository.Object);
            return cache;
        }

        private static JwtService Create(IConfiguration configuration, IAuthenticationService authentication, ReferenceDataCache cache) =>
            new(configuration, authentication, cache, NullLogger<JwtService>.Instance);

        // The role claim is written under its JWT name "role", not the ClaimTypes.Role URI
        private const string RoleClaim = "role";

        private static JwtSecurityToken ReadToken(string token) => new JwtSecurityTokenHandler().ReadJwtToken(token);

        [Fact]
        public void Constructor_WithoutSecret_Throws()
        {
            var act = () => Create(Configuration(secret: null), Authentication(true).Object, new ReferenceDataCache(NullLogger<ReferenceDataCache>.Instance));

            act.Should().Throw<InvalidOperationException>().WithMessage("*JWT Secret not configured*");
        }

        [Fact]
        public void Constructor_ReadsExpirationFromConfiguration()
        {
            var service = Create(Configuration(expirationMinutes: "15"), Authentication(true).Object,
                new ReferenceDataCache(NullLogger<ReferenceDataCache>.Instance));

            service.ExpirationMinutes.Should().Be(15);
        }

        [Fact]
        public void Constructor_WithoutExpiration_DefaultsToSixtyMinutes()
        {
            var service = Create(Configuration(), Authentication(true).Object,
                new ReferenceDataCache(NullLogger<ReferenceDataCache>.Instance));

            service.ExpirationMinutes.Should().Be(60);
        }

        [Fact]
        public void GenerateToken_InvalidCredentials_ReturnsNull()
        {
            var service = Create(Configuration(), Authentication(false).Object,
                new ReferenceDataCache(NullLogger<ReferenceDataCache>.Instance));

            service.GenerateToken("fraud-analyst", "wrong").Should().BeNull();
        }

        [Fact]
        public void GenerateToken_WhenLoginsNotLoadedFromDatabase_GivesTheAnalystRole()
        {
            var service = Create(Configuration(), Authentication(true).Object,
                new ReferenceDataCache(NullLogger<ReferenceDataCache>.Instance));

            var result = service.GenerateToken("fraud-analyst", "pw");

            result.Should().NotBeNull();
            ReadToken(result!.Value.token).Claims
                .Where(c => c.Type == RoleClaim).Select(c => c.Value)
                .Should().Equal("Analyst");
        }

        [Fact]
        public async Task GenerateToken_WhenLoadedFromDatabase_GivesTheDatabaseRole()
        {
            var cache = await DatabaseCache("fraud-admin", loginRoleId: 1, roleName: "Admin");
            var service = Create(Configuration(), Authentication(true).Object, cache);

            var result = service.GenerateToken("fraud-admin", "pw");

            ReadToken(result!.Value.token).Claims
                .Where(c => c.Type == RoleClaim).Select(c => c.Value)
                .Should().Equal("Admin");
        }

        [Fact]
        public async Task GenerateToken_LoginWithNoMatchingRole_IssuesTokenWithoutRoles()
        {
            // The login points at role 99, which does not exist, so no role claim is added
            var cache = await DatabaseCache("fraud-orphan", loginRoleId: 99);
            var service = Create(Configuration(), Authentication(true).Object, cache);

            var result = service.GenerateToken("fraud-orphan", "pw");

            result.Should().NotBeNull();
            ReadToken(result!.Value.token).Claims.Should().NotContain(c => c.Type == RoleClaim);
        }

        [Fact]
        public void GenerateToken_ReturnsAVerifiableTokenWithTheUserAndIssuer()
        {
            var service = Create(Configuration(), Authentication(true).Object,
                new ReferenceDataCache(NullLogger<ReferenceDataCache>.Instance));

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
            var service = Create(Configuration(expirationMinutes: "30"), Authentication(true).Object,
                new ReferenceDataCache(NullLogger<ReferenceDataCache>.Instance));

            var result = service.GenerateToken("fraud-analyst", "pw");

            var lifetime = ReadToken(result!.Value.token).ValidTo - ReadToken(result.Value.token).ValidFrom;
            lifetime.Should().BeCloseTo(TimeSpan.FromMinutes(30), TimeSpan.FromSeconds(5));
        }
    }
}
