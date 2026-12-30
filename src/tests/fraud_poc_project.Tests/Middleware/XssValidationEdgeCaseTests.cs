using FluentAssertions;
using fraud_poc_project.Middleware;
using Xunit;

namespace fraud_poc_project.Tests.Middleware
{
    /// <summary>
    /// Edge cases for XSSValidation.IsPotentialXSS: suspicious characters at the very end of the input,
    /// and input where the scan runs out before finding a match.
    /// </summary>
    public class XssValidationEdgeCaseTests
    {
        [Theory]
        [InlineData("abc<")]
        [InlineData("abc%")]
        [InlineData("abc&")]
        public void IsPotentialXSS_SuspiciousCharacterAsLastCharacter_ReturnsFalse(string input)
        {
            XSSValidation.IsPotentialXSS(input).Should().BeFalse("a trailing character has nothing after it to form a pattern");
        }

        [Theory]
        [InlineData("%3C")]
        [InlineData("%3Cx")]
        public void IsPotentialXSS_ShortPercentEncodedTag_ReturnsFalse(string input)
        {
            XSSValidation.IsPotentialXSS(input).Should().BeFalse();
        }

        [Fact]
        public void IsPotentialXSS_AmpersandNotFollowedByHash_ScansToEndAndReturnsFalse()
        {
            XSSValidation.IsPotentialXSS("a&b").Should().BeFalse();
        }

        [Fact]
        public void IsPotentialXSS_EmptyString_ReturnsFalse()
        {
            XSSValidation.IsPotentialXSS(string.Empty).Should().BeFalse();
        }
    }
}
