using FluentAssertions;
using fraud_poc_project.Security;
using fraud_poc_project.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace fraud_poc_project.Tests.Services
{
    /// <summary>
    /// Tests for API_USERNAME / API_PASSWORD parsing ("policy:username" pairs matched by position)
    /// and for mapping each policy to its JWT roles.
    /// </summary>
    public class AuthenticationServiceTests
    {
        private static AuthenticationService Create(string? apiUsername, string? apiPassword)
        {
            var values = new Dictionary<string, string?>
            {
                ["API_USERNAME"] = apiUsername,
                ["API_PASSWORD"] = apiPassword
            };
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
            return new AuthenticationService(configuration, NullLogger<AuthenticationService>.Instance);
        }

        [Fact(DisplayName = "Each username matches only its own password and returns its policy")]
        public void Authenticate_MatchingPair_ReturnsPolicyForThatEntry()
        {
            var service = Create("1:alice,2:bob,3:carol", "pw-alice,pw-bob,pw-carol");

            service.Authenticate("alice", "pw-alice").Should().Be(AppPolicies.Analyst);
            service.Authenticate("bob", "pw-bob").Should().Be(AppPolicies.Admin);
            service.Authenticate("carol", "pw-carol").Should().Be(AppPolicies.AnalystOrAdmin);
        }

        [Fact(DisplayName = "A valid username with another entry's password is rejected")]
        public void Authenticate_PasswordFromAnotherEntry_ReturnsNull()
        {
            var service = Create("1:alice,2:bob", "pw-alice,pw-bob");

            service.Authenticate("alice", "pw-bob").Should().BeNull();
            service.Authenticate("bob", "pw-alice").Should().BeNull();
        }

        [Fact(DisplayName = "An unknown username is rejected")]
        public void Authenticate_UnknownUsername_ReturnsNull()
        {
            var service = Create("1:alice", "pw-alice");

            service.Authenticate("mallory", "pw-alice").Should().BeNull();
        }

        [Theory(DisplayName = "Empty username or password is rejected")]
        [InlineData("", "pw-alice")]
        [InlineData("alice", "")]
        [InlineData(" ", "pw-alice")]
        public void Authenticate_EmptyCredentials_ReturnsNull(string username, string password)
        {
            var service = Create("1:alice", "pw-alice");

            service.Authenticate(username, password).Should().BeNull();
        }

        [Fact(DisplayName = "Username may contain colons; only the first colon separates the policy")]
        public void Parse_UsernameWithColon_KeepsRestOfUsername()
        {
            var service = Create("1:svc:alice", "pw-alice");

            service.Authenticate("svc:alice", "pw-alice").Should().Be(AppPolicies.Analyst);
        }

        [Theory(DisplayName = "Malformed configuration fails at startup")]
        [InlineData("alice", "pw-alice")]           // no policy prefix
        [InlineData(":alice", "pw-alice")]          // empty policy
        [InlineData("x:alice", "pw-alice")]         // policy is not a number
        [InlineData("9:alice", "pw-alice")]         // number is not an AppPolicies value
        [InlineData("1:alice,2:bob", "pw-alice")]   // more usernames than passwords
        [InlineData("1:alice", "pw-alice,pw-bob")]  // more passwords than usernames
        [InlineData("1:", "pw-alice")]              // empty username
        [InlineData("1:alice", "")]                 // empty password
        public void Constructor_MalformedConfiguration_Throws(string apiUsername, string apiPassword)
        {
            var act = () => Create(apiUsername, apiPassword);

            act.Should().Throw<InvalidOperationException>();
        }

        [Fact(DisplayName = "Configuration errors do not reveal the configured values")]
        public void Constructor_ErrorMessage_DoesNotContainSecrets()
        {
            var act = () => Create("alice,2:bob", "pw-super-secret");

            act.Should().Throw<InvalidOperationException>()
                .Which.Message.Should().NotContain("alice")
                .And.NotContain("pw-super-secret");
        }

        [Fact(DisplayName = "Missing configuration fails at startup")]
        public void Constructor_MissingSettings_Throws()
        {
            var act = () => Create(null, null);

            act.Should().Throw<InvalidOperationException>();
        }

        [Theory(DisplayName = "Each policy maps to its JWT role")]
        [InlineData(AppPolicies.Analyst, AppRoles.Analyst)]
        [InlineData(AppPolicies.Admin, AppRoles.Admin)]
        public void RolesFor_EachPolicy_ReturnsExpectedRole(AppPolicies policy, string expectedRole)
        {
            fraud_poc_project.Services.JwtService.RolesFor(policy).Should().Equal(expectedRole);
        }

        [Fact(DisplayName = "AnalystOrAdmin maps to both the Analyst and Admin roles")]
        public void RolesFor_AnalystOrAdmin_ReturnsBothRoles()
        {
            fraud_poc_project.Services.JwtService.RolesFor(AppPolicies.AnalystOrAdmin)
                .Should().BeEquivalentTo(new[] { AppRoles.Analyst, AppRoles.Admin });
        }

        [Fact(DisplayName = "Every policy in the enum has a role mapping")]
        public void RolesFor_AllPolicies_AreMapped()
        {
            foreach (var policy in Enum.GetValues<AppPolicies>())
            {
                var act = () => fraud_poc_project.Services.JwtService.RolesFor(policy);

                act.Should().NotThrow();
                act().Should().NotBeEmpty();
            }
        }
    }
}
