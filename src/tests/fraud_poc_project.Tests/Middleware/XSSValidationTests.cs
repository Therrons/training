using FluentAssertions;
using fraud_poc_project.Middleware;
using Xunit;

namespace fraud_poc_project.Tests.Middleware
{
    /// <summary>
    /// Unit tests for XSSValidation.IsPotentialXSS, the pure string check used by the XSS middleware.
    /// </summary>
    public class XssValidationTests
    {
        [Theory]
        [InlineData("<script>alert(1)</script>")]
        [InlineData("<img src=x onerror=alert(1)>")]
        [InlineData("</div>")]
        [InlineData("<!-- comment -->")]
        [InlineData("<?xml version='1.0'?>")]
        public void IsPotentialXSS_TagLikeInput_ReturnsTrue(string input)
        {
            XSSValidation.IsPotentialXSS(input).Should().BeTrue();
        }

        [Theory]
        [InlineData("&#60;script&#62;")]
        [InlineData("&#x3c;b&#x3e;")]
        public void IsPotentialXSS_NumericCharacterReference_ReturnsTrue(string input)
        {
            XSSValidation.IsPotentialXSS(input).Should().BeTrue();
        }

        [Theory]
        [InlineData("%3Cscript%3E")]
        [InlineData("%3cscript%3e")]
        public void IsPotentialXSS_PercentEncodedTag_ReturnsTrue(string input)
        {
            XSSValidation.IsPotentialXSS(input).Should().BeTrue();
        }

        [Theory]
        [InlineData("")]
        [InlineData("normal text")]
        [InlineData("CUST-001")]
        [InlineData("a < b")]
        [InlineData("fraud & risk")]
        [InlineData("100% approved")]
        [InlineData("2026-12-10 09:30:00")]
        public void IsPotentialXSS_PlainInput_ReturnsFalse(string input)
        {
            XSSValidation.IsPotentialXSS(input).Should().BeFalse();
        }

        [Fact]
        public void IsPotentialXSS_TagHiddenInsideLongerText_ReturnsTrue()
        {
            XSSValidation.IsPotentialXSS("customer note: hello <b>world</b>").Should().BeTrue();
        }
    }
}
