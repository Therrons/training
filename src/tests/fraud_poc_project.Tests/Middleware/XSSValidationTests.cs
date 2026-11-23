using FluentAssertions;
using fraud_poc_project.Middleware;
using Xunit;

namespace fraud_poc_project.Tests.Middleware
{
    public class XSSValidationTests
    {
        [Theory]
        [InlineData("<script>alert(1)</script>")]
        [InlineData("<b>bold</b>")]
        [InlineData("</div>")]
        [InlineData("<!-- comment -->")]
        [InlineData("<?xml version>")]
        [InlineData("&#60;img&#62;")]
        [InlineData("%3Cscript%3E")]
        [InlineData("%3c!--x")]
        [InlineData("%3Cscript")]
        public void IsPotentialXSS_MarkupPatterns_ReturnsTrue(string input)
        {
            XSSValidation.IsPotentialXSS(input).Should().BeTrue();
        }

        [Theory]
        [InlineData("")]
        [InlineData("plain text")]
        [InlineData("5 < 6")]
        [InlineData("Tom & Jerry")]
        [InlineData("a trailing <")]
        [InlineData("100%")]
        [InlineData("100%3C")]
        [InlineData("%3C1abc")]
        [InlineData("x%3Cx")]
        [InlineData("&amp;")]
        [InlineData("a&")]
        public void IsPotentialXSS_SafeText_ReturnsFalse(string input)
        {
            XSSValidation.IsPotentialXSS(input).Should().BeFalse();
        }
    }
}
