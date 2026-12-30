using FluentAssertions;
using fraud_poc_project.Tests.Integration.Fixtures;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Xunit;

namespace fraud_poc_project.Tests.Integration.Api
{
    /// <summary>
    /// Checks that each API login gets the role for its policy and that the endpoints enforce it.
    /// Test credentials are set in ApiTestFixture:
    ///   1:fraud-analyst  -> Analyst policy      (password SecurePass123!)
    ///   2:fraud-admin    -> Admin policy        (password AdminPass456!)
    ///   3:fraud-analyst-or-admin -> AnalystOrAdmin policy (password MixedPass789!)
    /// </summary>
    [Collection("API Integration Tests")]
    public class RoleAccessApiTests
    {
        private const string AnalystUser = "fraud-analyst";
        private const string AnalystPassword = "SecurePass123!";
        private const string AdminUser = "fraud-admin";
        private const string AdminPassword = "AdminPass456!";
        private const string MixedUser = "fraud-analyst-or-admin";
        private const string MixedPassword = "MixedPass789!";

        // Admin-only endpoint. Authorization runs before the action, so count=0 is
        // rejected with 400 for an authorised caller and nothing is produced to Kafka.
        private const string AdminOnlyPath = "/api/load/simulate?count=0";

        private readonly ApiTestFixture _fixture;

        public RoleAccessApiTests(ApiTestFixture fixture)
        {
            _fixture = fixture;
            _fixture.DeauthorizeClient();
        }

        [Fact(DisplayName = "Admin login receives the Admin role only")]
        public async Task AdminLogin_TokenHasAdminRoleOnly()
        {
            var (status, token) = await LoginAsync(AdminUser, AdminPassword);

            status.Should().Be(HttpStatusCode.OK);
            Roles(token!).Should().BeEquivalentTo(new[] { "Admin" });
        }

        [Fact(DisplayName = "Analyst login receives the Analyst role only")]
        public async Task AnalystLogin_TokenHasAnalystRoleOnly()
        {
            var (status, token) = await LoginAsync(AnalystUser, AnalystPassword);

            status.Should().Be(HttpStatusCode.OK);
            Roles(token!).Should().BeEquivalentTo(new[] { "Analyst" });
        }

        [Fact(DisplayName = "AnalystOrAdmin login receives the Analyst and Admin roles")]
        public async Task MixedLogin_TokenHasAnalystAndAdminRoles()
        {
            var (status, token) = await LoginAsync(MixedUser, MixedPassword);

            status.Should().Be(HttpStatusCode.OK);
            Roles(token!).Should().BeEquivalentTo(new[] { "Analyst", "Admin" });
        }

        [Fact(DisplayName = "Analyst token is refused on the Admin-only endpoint")]
        public async Task AnalystToken_AdminEndpoint_ReturnsForbidden()
        {
            var (_, token) = await LoginAsync(AnalystUser, AnalystPassword);

            var response = await SendAsync(HttpMethod.Post, AdminOnlyPath, token!);

            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        [Fact(DisplayName = "Admin token is accepted on the Admin-only endpoint")]
        public async Task AdminToken_AdminEndpoint_IsAuthorised()
        {
            var (_, token) = await LoginAsync(AdminUser, AdminPassword);

            var response = await SendAsync(HttpMethod.Post, AdminOnlyPath, token!);

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest,
                "the request is authorised and only fails validation (count must be at least 1)");
        }

        [Fact(DisplayName = "AnalystOrAdmin token is accepted on the AnalystOrAdmin endpoint")]
        public async Task MixedToken_AnalystOrAdminEndpoint_IsAuthorised()
        {
            var (_, token) = await LoginAsync(MixedUser, MixedPassword);

            var response = await SendAsync(HttpMethod.Get, "/api/fraud/events", token!);

            response.StatusCode.Should().NotBe(HttpStatusCode.Unauthorized);
            response.StatusCode.Should().NotBe(HttpStatusCode.Forbidden);
        }

        [Fact(DisplayName = "Analyst token is accepted on the Analyst metrics endpoint")]
        public async Task AnalystToken_MetricsEndpoint_IsAuthorised()
        {
            var (_, token) = await LoginAsync(AnalystUser, AnalystPassword);

            var response = await SendAsync(HttpMethod.Get, "/api/metrics/summary", token!);

            response.StatusCode.Should().NotBe(HttpStatusCode.Unauthorized);
            response.StatusCode.Should().NotBe(HttpStatusCode.Forbidden);
        }

        [Fact(DisplayName = "Admin login with the Analyst password is rejected")]
        public async Task AdminUsername_WithAnalystPassword_ReturnsUnauthorized()
        {
            var (status, token) = await LoginAsync(AdminUser, AnalystPassword);

            status.Should().Be(HttpStatusCode.Unauthorized);
            token.Should().BeNull();
        }

        private async Task<(HttpStatusCode Status, string? Token)> LoginAsync(string username, string password)
        {
            var response = await _fixture.Client.PostAsJsonAsync("/api/fraud/login", new { username, password });

            if (response.StatusCode != HttpStatusCode.OK)
            {
                return (response.StatusCode, null);
            }

            var content = await response.Content.ReadFromJsonAsync<LoginResponse>();
            return (response.StatusCode, content?.Token);
        }

        private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string token)
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await _fixture.Client.SendAsync(request);
        }

        private static IEnumerable<string> Roles(string token)
        {
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
            return jwt.Claims.Where(c => c.Type == "role").Select(c => c.Value).ToList();
        }

        private class LoginResponse
        {
            [JsonPropertyName("token")]
            public string Token { get; set; } = string.Empty;
        }
    }
}
