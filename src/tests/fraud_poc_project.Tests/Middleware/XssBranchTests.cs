using FluentAssertions;
using fraud_poc_project.CustomAttributes;
using fraud_poc_project.Middleware;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace fraud_poc_project.Tests.Middleware
{
    /// <summary>
    /// Branch coverage for the XSS checks: letter case in tags, encoded tags followed by different characters,
    /// the middleware constructor guard, and requests whose path is empty.
    /// </summary>
    public class XssBranchTests
    {
        [Theory]
        [InlineData("<SCRIPT>")]
        [InlineData("<Script>")]
        public void IsPotentialXSS_UpperCaseTag_ReturnsTrue(string input)
        {
            XSSValidation.IsPotentialXSS(input).Should().BeTrue();
        }

        [Theory]
        [InlineData("<1")]
        [InlineData("<9abc")]
        public void IsPotentialXSS_LessThanFollowedByDigit_ReturnsFalse(string input)
        {
            XSSValidation.IsPotentialXSS(input).Should().BeFalse();
        }

        [Theory]
        [InlineData("%3C!--x")]
        [InlineData("%3C/abc")]
        [InlineData("%3C?xyz")]
        [InlineData("%3Cscript")]
        public void IsPotentialXSS_EncodedLessThanFollowedByTagCharacter_ReturnsTrue(string input)
        {
            XSSValidation.IsPotentialXSS(input).Should().BeTrue();
        }

        [Fact]
        public void IsPotentialXSS_EncodedLessThanFollowedBySpace_ReturnsFalse()
        {
            XSSValidation.IsPotentialXSS("%3C xyz").Should().BeFalse();
        }

        [Fact]
        public void Constructor_WithNullNext_ThrowsArgumentNullException()
        {
            var act = () => new CheckForXssMiddleware(null!);

            act.Should().Throw<ArgumentNullException>();
        }

        [Fact]
        public async Task InvokeAsync_EndpointWithAttributeAndEmptyPath_SkipsPathCheckAndCallsNext()
        {
            var context = new DefaultHttpContext();
            context.SetEndpoint(new Endpoint(_ => Task.CompletedTask,
                new EndpointMetadataCollection(new ValidateXssAttribute()), "test"));
            context.Request.Path = PathString.Empty;
            var called = false;

            await new CheckForXssMiddleware(_ => { called = true; return Task.CompletedTask; })
                .InvokeAsync(context);

            called.Should().BeTrue();
            context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        }
    }
}
