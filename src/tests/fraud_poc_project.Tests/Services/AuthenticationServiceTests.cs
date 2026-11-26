using FluentAssertions;
using fraud_poc_project.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace fraud_poc_project.Tests.Services
{
    public class AuthenticationServiceTests
    {
        private const string ConfiguredUser = "configured-user";
        private const string ConfiguredPassword = "configured-password";

        private static IConfiguration Configuration(bool includeUsername = true, bool includePassword = true)
        {
            var values = new Dictionary<string, string?>();
            if (includeUsername) values["API_USERNAME"] = ConfiguredUser;
            if (includePassword) values["API_PASSWORD"] = ConfiguredPassword;

            return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        }

        private static AuthenticationService Create(IConfiguration configuration) =>
            new(configuration, NullLogger<AuthenticationService>.Instance);

        [Fact]
        public void ValidCredentials_ReturnsTrue()
        {
            Create(Configuration()).ValidateCredentials(ConfiguredUser, ConfiguredPassword).Should().BeTrue();
        }

        [Fact]
        public void WrongPassword_ReturnsFalse()
        {
            Create(Configuration()).ValidateCredentials(ConfiguredUser, "wrong").Should().BeFalse();
        }

        [Fact]
        public void UnknownUser_ReturnsFalse()
        {
            Create(Configuration()).ValidateCredentials("someone-else", ConfiguredPassword).Should().BeFalse();
        }

        [Fact]
        public void EmptyUsernameOrPassword_ReturnsFalse()
        {
            var service = Create(Configuration());

            service.ValidateCredentials(" ", ConfiguredPassword).Should().BeFalse();
            service.ValidateCredentials(ConfiguredUser, "").Should().BeFalse();
        }

        [Fact]
        public void MissingUsername_ThrowsAtStartup()
        {
            var act = () => Create(Configuration(includeUsername: false));

            act.Should().Throw<InvalidOperationException>().WithMessage("*API_USERNAME*");
        }

        [Fact]
        public void MissingPassword_ThrowsAtStartup()
        {
            var act = () => Create(Configuration(includePassword: false));

            act.Should().Throw<InvalidOperationException>().WithMessage("*API_PASSWORD*");
        }

        [Fact]
        public void BlankConfiguredPassword_ThrowsAtStartup()
        {
            var values = new Dictionary<string, string?> { ["API_USERNAME"] = ConfiguredUser, ["API_PASSWORD"] = "  " };
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

            var act = () => Create(configuration);

            act.Should().Throw<InvalidOperationException>().WithMessage("*API_PASSWORD*");
        }
    }
}
