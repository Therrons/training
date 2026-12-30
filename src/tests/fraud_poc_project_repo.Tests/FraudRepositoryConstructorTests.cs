using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace fraud_poc_project_repo.Tests
{
    /// <summary>
    /// Constructor checks for FraudRepository. These do not open a database connection.
    /// </summary>
    public class FraudRepositoryConstructorTests
    {
        [Fact]
        public void Constructor_WithoutConnectionString_ThrowsInvalidOperationException()
        {
            // Arrange: no ConnectionStrings:PostgreSQL entry
            var configuration = new ConfigurationBuilder().Build();

            // Act
            var act = () => new FraudRepository(configuration, NullLogger<FraudRepository>.Instance);

            // Assert
            act.Should().Throw<InvalidOperationException>()
                .WithMessage("*ConnectionStrings:PostgreSQL*");
        }

        [Fact]
        public void Constructor_WithoutSchema_DefaultsToFr()
        {
            // Arrange: connection string set, Database:DBSchema missing
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:PostgreSQL"] = "Host=localhost;Database=fraud_db"
                })
                .Build();

            // Act
            var repository = new FraudRepository(configuration, NullLogger<FraudRepository>.Instance);

            // Assert: the schema field is private, so read it to confirm the default
            var schema = typeof(FraudRepository)
                .GetField("_schema", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .GetValue(repository);
            schema.Should().Be("fr");
        }

        [Fact]
        public void Constructor_WithSchema_UsesConfiguredSchema()
        {
            // Arrange
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:PostgreSQL"] = "Host=localhost;Database=fraud_db",
                    ["Database:DBSchema"] = "custom_schema"
                })
                .Build();

            // Act
            var repository = new FraudRepository(configuration, NullLogger<FraudRepository>.Instance);

            // Assert
            var schema = typeof(FraudRepository)
                .GetField("_schema", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .GetValue(repository);
            schema.Should().Be("custom_schema");
        }
    }
}
