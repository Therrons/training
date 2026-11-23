using FluentAssertions;
using fraud_poc_project.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using System.Net;
using System.Threading.RateLimiting;
using Xunit;

namespace fraud_poc_project.Tests.Configuration
{
    public class RequestProtectionTests
    {
        [Fact]
        public void ClientKey_UsesTheRemoteAddress()
        {
            var context = new DefaultHttpContext();
            context.Connection.RemoteIpAddress = IPAddress.Parse("10.1.2.3");

            RequestProtectionConfiguration.ClientKey(context).Should().Be("10.1.2.3");
        }

        [Fact]
        public void ClientKey_WithoutAnAddress_IsUnknown()
        {
            RequestProtectionConfiguration.ClientKey(new DefaultHttpContext()).Should().Be("unknown");
        }

        [Fact]
        public void FixedWindow_AllowsTheLimitPerMinuteWithoutQueueing()
        {
            var options = RequestProtectionConfiguration.FixedWindow(7);

            options.PermitLimit.Should().Be(7);
            options.Window.Should().Be(TimeSpan.FromMinutes(1));
            options.QueueLimit.Should().Be(0);
        }

        [Fact]
        public async Task LoginPolicy_RejectsRequestsOverTheLimitWith429()
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Test" });
            // Set explicitly: the integration fixture raises this limit through an environment variable
            builder.Configuration["RequestProtection:LoginAttemptsPerMinute"] = "10";
            builder.AddRequestProtection();
            builder.WebHost.UseTestServer();

            var app = builder.Build();
            app.UseRateLimiter();
            app.MapGet("/login", () => "ok").RequireRateLimiting(RequestProtectionConfiguration.LoginPolicy);
            await app.StartAsync();

            var client = app.GetTestClient();
            var statuses = new List<HttpStatusCode>();
            for (var i = 0; i < RequestProtectionConfiguration.DefaultLoginAttemptsPerMinute + 1; i++)
            {
                statuses.Add((await client.GetAsync("/login")).StatusCode);
            }

            statuses.Take(RequestProtectionConfiguration.DefaultLoginAttemptsPerMinute)
                .Should().AllSatisfy(s => s.Should().Be(HttpStatusCode.OK));
            statuses.Last().Should().Be(HttpStatusCode.TooManyRequests);

            await app.StopAsync();
        }
    }
}
