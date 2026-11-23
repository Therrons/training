using FluentAssertions;
using fraud_poc_project.Services;
using fraud_poc_project_buss.Dto;
using fraud_poc_project_buss.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace fraud_poc_project.Tests.Services
{
    public class AuthenticationServiceTests
    {
        private const string ConfiguredUser = "configured-user";
        private const string ConfiguredPassword = "configured-password";

        private static IConfiguration Configuration(bool includeCredentials = true)
        {
            var values = new Dictionary<string, string?>();
            if (includeCredentials)
            {
                values["API_USERNAME"] = ConfiguredUser;
                values["API_PASSWORD"] = ConfiguredPassword;
            }
            return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        }

        private static IOptions<LoginSecuritySettings> Security(bool allowFallback) =>
            Options.Create(new LoginSecuritySettings { AllowConfiguredCredentialFallback = allowFallback });

        // Loads the cache from a repository mock. loginsAvailable = false makes the login query fail.
        private static async Task<ReferenceDataCache> LoadedCache(bool loginsAvailable, params (string user, string password)[] logins)
        {
            var repository = new Mock<IFraudRepository>();
            repository.Setup(r => r.GetRoleResultsAsync()).ReturnsAsync(new List<Roles>());
            if (loginsAvailable)
            {
                repository.Setup(r => r.GetUsersResultsAsync()).ReturnsAsync(
                    logins.Select(l => new Logins { UserserName = l.user, PassWord = PasswordHasher.Hash(l.password), RoleId = 2 }).ToList());
            }
            else
            {
                repository.Setup(r => r.GetUsersResultsAsync()).ThrowsAsync(new InvalidOperationException("database down"));
            }

            var cache = new ReferenceDataCache(NullLogger<ReferenceDataCache>.Instance);
            await cache.LoadAsync(repository.Object);
            return cache;
        }

        private static AuthenticationService Create(IConfiguration configuration, ReferenceDataCache cache, bool allowFallback) =>
            new(configuration, Security(allowFallback), cache, NullLogger<AuthenticationService>.Instance);

        [Fact]
        public async Task DatabaseLogins_ValidPassword_ReturnsTrue()
        {
            var cache = await LoadedCache(true, ("fraud-analyst", "db-password"));

            Create(Configuration(), cache, allowFallback: false)
                .ValidateCredentials("fraud-analyst", "db-password").Should().BeTrue();
        }

        [Fact]
        public async Task DatabaseLogins_WrongPassword_ReturnsFalse()
        {
            var cache = await LoadedCache(true, ("fraud-analyst", "db-password"));

            Create(Configuration(), cache, allowFallback: false)
                .ValidateCredentials("fraud-analyst", "wrong").Should().BeFalse();
        }

        [Fact]
        public async Task DatabaseLogins_UnknownUser_ReturnsFalse()
        {
            var cache = await LoadedCache(true, ("fraud-analyst", "db-password"));

            Create(Configuration(), cache, allowFallback: false)
                .ValidateCredentials("someone-else", "db-password").Should().BeFalse();
        }

        [Fact]
        public async Task DatabaseIsAuthoritative_WhenLoaded_ConfiguredCredentialsAreRejected()
        {
            // Fallback is on, but the database has loaded, so the configured pair must not be accepted
            var cache = await LoadedCache(true, ("fraud-analyst", "db-password"));

            Create(Configuration(), cache, allowFallback: true)
                .ValidateCredentials(ConfiguredUser, ConfiguredPassword).Should().BeFalse();
        }

        [Fact]
        public async Task DatabaseUnavailable_FallbackDisabled_ReturnsFalse()
        {
            var cache = await LoadedCache(loginsAvailable: false);

            Create(Configuration(), cache, allowFallback: false)
                .ValidateCredentials(ConfiguredUser, ConfiguredPassword).Should().BeFalse();
        }

        [Fact]
        public async Task DatabaseUnavailable_FallbackEnabled_ValidConfiguredCredentials_ReturnsTrue()
        {
            var cache = await LoadedCache(loginsAvailable: false);

            Create(Configuration(), cache, allowFallback: true)
                .ValidateCredentials(ConfiguredUser, ConfiguredPassword).Should().BeTrue();
        }

        [Fact]
        public async Task DatabaseUnavailable_FallbackEnabled_WrongConfiguredPassword_ReturnsFalse()
        {
            var cache = await LoadedCache(loginsAvailable: false);

            Create(Configuration(), cache, allowFallback: true)
                .ValidateCredentials(ConfiguredUser, "wrong").Should().BeFalse();
        }

        [Fact]
        public async Task EmptyUsernameOrPassword_ReturnsFalse()
        {
            var cache = await LoadedCache(true, ("fraud-analyst", "db-password"));
            var service = Create(Configuration(), cache, allowFallback: false);

            service.ValidateCredentials(" ", "db-password").Should().BeFalse();
            service.ValidateCredentials("fraud-analyst", "").Should().BeFalse();
        }

        [Fact]
        public async Task FallbackEnabled_MissingConfiguredUsername_ThrowsAtStartup()
        {
            var cache = await LoadedCache(loginsAvailable: false);

            var act = () => Create(Configuration(includeCredentials: false), cache, allowFallback: true);

            act.Should().Throw<InvalidOperationException>().WithMessage("*API_USERNAME*");
        }

        [Fact]
        public async Task FallbackDisabled_DoesNotRequireConfiguredCredentials()
        {
            var cache = await LoadedCache(true, ("fraud-analyst", "db-password"));

            var act = () => Create(Configuration(includeCredentials: false), cache, allowFallback: false);

            act.Should().NotThrow();
        }
    }
}
