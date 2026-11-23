using FluentAssertions;
using Xunit;

namespace fraud_poc_project_repo.Tests
{
    public class SchemaNameTests
    {
        [Theory]
        [InlineData("fr")]
        [InlineData("fraud_poc_2")]
        [InlineData("_private")]
        public void Validate_PlainIdentifier_IsAccepted(string schema)
        {
            SchemaName.Validate(schema).Should().Be(schema);
        }

        [Theory]
        [InlineData("")]
        [InlineData("fr; DROP TABLE x")]
        [InlineData("fr\"")]
        [InlineData("Fr")]
        [InlineData("1fr")]
        [InlineData("fr.public")]
        [InlineData(null)]
        public void Validate_AnythingElse_IsRejected(string? schema)
        {
            var act = () => SchemaName.Validate(schema);

            act.Should().Throw<InvalidOperationException>();
        }
    }
}
