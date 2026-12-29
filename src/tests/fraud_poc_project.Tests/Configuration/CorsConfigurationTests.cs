using FluentAssertions;
using fraud_poc_project.Configuration;
using fraud_poc_project_buss.Models.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace fraud_poc_project.Tests.Configuration
{
    /// <summary>
    /// CORS policy is added only when CORS is enabled in AppSettings.
    /// </summary>
    public class CorsConfigurationTests
    {
        private static CorsOptions BuildCorsOptions(CorsSettings? corsSettings)
        {
            var builder = WebApplication.CreateBuilder();
            builder.AddCorsConfiguration();

            var appSettings = new AppSettings();
            appSettings.CORS = corsSettings!;
            builder.Services.AddSingleton<IOptions<AppSettings>>(Options.Create(appSettings));

            return builder.Services.BuildServiceProvider().GetRequiredService<IOptions<CorsOptions>>().Value;
        }

        [Fact]
        public void AddCorsConfiguration_WhenEnabled_AddsDefaultPolicy()
        {
            var options = BuildCorsOptions(new CorsSettings
            {
                Enabled = true,
                Origins = new[] { "https://dashboard.example.test" }
            });

            options.GetPolicy(options.DefaultPolicyName).Should().NotBeNull();
        }

        [Fact]
        public void AddCorsConfiguration_WhenDisabled_AddsNoPolicy()
        {
            var options = BuildCorsOptions(new CorsSettings { Enabled = false });

            options.GetPolicy(options.DefaultPolicyName).Should().BeNull();
        }

        [Fact]
        public void AddCorsConfiguration_WhenSettingsMissing_AddsNoPolicy()
        {
            var options = BuildCorsOptions(null);

            options.GetPolicy(options.DefaultPolicyName).Should().BeNull();
        }
    }
}
