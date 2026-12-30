using FluentAssertions;
using fraud_poc_project.Security;
using fraud_poc_project.Services;
using Xunit;

namespace fraud_poc_project.Tests.Services
{
    /// <summary>
    /// Tests for JwtService.RolesFor, including the guard for a policy value that is not defined.
    /// </summary>
    public class JwtServiceRolesTests
    {
        [Fact]
        public void RolesFor_UnknownPolicy_Throws()
        {
            var act = () => JwtService.RolesFor((AppPolicies)999);

            act.Should().Throw<ArgumentOutOfRangeException>();
        }
    }
}
