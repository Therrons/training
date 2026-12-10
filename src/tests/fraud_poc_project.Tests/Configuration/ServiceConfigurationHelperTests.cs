using System.Reflection;
using FluentAssertions;
using fraud_poc_project.Configuration;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace fraud_poc_project.Tests.Configuration
{
    /// <summary>
    /// Tests for the small decisions in ServiceConfiguration: SSL mode and the create-database flag.
    /// </summary>
    public class ServiceConfigurationHelperTests
    {
        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void SslModeFor_LocalOrRancher_DisablesSsl(bool isLocal, bool isRancher)
        {
            ServiceConfiguration.SslModeFor(isLocal, isRancher).Should().Be("SSLMode=Disable;");
        }

        [Fact]
        public void RegisterRetryPipeline_WhenResilienceSectionIsMissing_ThrowsInvalidOperationException()
        {
            var builder = WebApplication.CreateBuilder();
            var method = typeof(ServiceConfiguration).GetMethod(
                "RegisterRetryPipeline",
                BindingFlags.NonPublic | BindingFlags.Static);

            method.Should().NotBeNull();

            var act = () => method!.Invoke(null, new object[] { builder });

            act.Should().Throw<TargetInvocationException>()
                .WithInnerException<InvalidOperationException>()
                .WithMessage("ResiliencePipeLineSettings section is missing from configuration.");
        }

        [Fact]
        public void SslModeFor_ProductionLikeEnvironment_RequiresSsl()
        {
            ServiceConfiguration.SslModeFor(isLocal: false, isRancher: false).Should().Be("SSLMode=Require;");
        }

        [Theory]
        [InlineData("yes")]
        [InlineData("true")]
        [InlineData("TRUE")]
        [InlineData("Yes")]
        public void ShouldCreateDatabase_YesOrTrueInAnyCase_ReturnsTrue(string flag)
        {
            ServiceConfiguration.ShouldCreateDatabase(flag).Should().BeTrue();
        }

        [Theory]
        [InlineData("no")]
        [InlineData("false")]
        [InlineData("")]
        [InlineData(null)]
        public void ShouldCreateDatabase_AnythingElseOrMissing_ReturnsFalse(string? flag)
        {
            ServiceConfiguration.ShouldCreateDatabase(flag).Should().BeFalse();
        }
    }
}
