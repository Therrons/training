using FluentAssertions;
using fraud_poc_project.Services;
using Xunit;

namespace fraud_poc_project.Tests.Services
{
    public class PasswordHasherTests
    {
        [Fact]
        public void Verify_WithTheOriginalPassword_ReturnsTrue()
        {
            var hash = PasswordHasher.Hash("SecurePass123!");

            PasswordHasher.Verify("SecurePass123!", hash).Should().BeTrue();
        }

        [Fact]
        public void Verify_WithAWrongPassword_ReturnsFalse()
        {
            var hash = PasswordHasher.Hash("SecurePass123!");

            PasswordHasher.Verify("SecurePass124!", hash).Should().BeFalse();
        }

        [Fact]
        public void Hash_UsesADifferentSaltEachTime()
        {
            var first = PasswordHasher.Hash("same-password");
            var second = PasswordHasher.Hash("same-password");

            first.Should().NotBe(second);
            PasswordHasher.Verify("same-password", first).Should().BeTrue();
            PasswordHasher.Verify("same-password", second).Should().BeTrue();
        }

        [Theory]
        [InlineData("", "PBKDF2-SHA256$310000$c2FsdA==$a2V5")]
        [InlineData("password", "")]
        [InlineData("password", null)]
        public void Verify_WithMissingInput_ReturnsFalse(string password, string? storedHash)
        {
            PasswordHasher.Verify(password, storedHash!).Should().BeFalse();
        }

        [Theory]
        [InlineData("PBKDF2-SHA256$310000$only-three-parts")]
        [InlineData("MD5$310000$c2FsdA==$a2V5")]
        [InlineData("PBKDF2-SHA256$not-a-number$c2FsdA==$a2V5")]
        [InlineData("PBKDF2-SHA256$310000$!!!not-base64!!!$a2V5")]
        [InlineData("PBKDF2-SHA256$310000$c2FsdA==$!!!not-base64!!!")]
        public void Verify_WithAMalformedHash_ReturnsFalse(string storedHash)
        {
            PasswordHasher.Verify("password", storedHash).Should().BeFalse();
        }
    }
}
