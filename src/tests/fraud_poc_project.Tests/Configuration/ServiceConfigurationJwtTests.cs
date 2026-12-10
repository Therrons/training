using FluentAssertions;
using fraud_poc_project.Configuration;
using Xunit;

namespace fraud_poc_project.Tests.Configuration
{
    /// <summary>
    /// Tests for the JWT signing-key guard. A missing, short or placeholder key must stop startup.
    /// </summary>
    public class ServiceConfigurationJwtTests
    {
        private const string ValidKey = "local-dev-only-jwt-signing-key-0123456789";

        [Fact]
        public void ValidateJwtSecret_WithValidKey_ReturnsKey()
        {
            ServiceConfiguration.ValidateJwtSecret(ValidKey).Should().Be(ValidKey);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void ValidateJwtSecret_WhenMissingOrBlank_Throws(string? secret)
        {
            var act = () => ServiceConfiguration.ValidateJwtSecret(secret);

            act.Should().Throw<InvalidOperationException>().WithMessage("*JwtSettings:Secret*");
        }

        [Fact]
        public void ValidateJwtSecret_WhenShorterThan32Characters_Throws()
        {
            var act = () => ServiceConfiguration.ValidateJwtSecret(new string('a', 31));

            act.Should().Throw<InvalidOperationException>().WithMessage("*32 characters*");
        }

        [Fact]
        public void ValidateJwtSecret_WhenExactly32Characters_IsAccepted()
        {
            var key = new string('k', 32);

            ServiceConfiguration.ValidateJwtSecret(key).Should().Be(key);
        }

        [Theory]
        [InlineData("your-super-duper-secret-key-that-is-long-enough")]
        [InlineData("YOUR-SUPER-DUPER-SECRET-KEY-THAT-IS-LONG-ENOUGH")]
        public void ValidateJwtSecret_WhenPlaceholder_Throws(string placeholder)
        {
            var act = () => ServiceConfiguration.ValidateJwtSecret(placeholder);

            act.Should().Throw<InvalidOperationException>();
        }
    }
}
