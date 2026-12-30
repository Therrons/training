using FluentAssertions;
using fraud_poc_project.Utilities;
using Xunit;

namespace fraud_poc_project.Tests.Utilities
{
    /// <summary>
    /// Unit tests for PathUtility. Only paths are checked; the tests create directories only under the system temp folder.
    /// </summary>
    public class PathUtilityTests
    {
        private static string Base => PathUtility.GetApplicationBaseDirectory();

        [Fact]
        public void GetApplicationBaseDirectory_ReturnsAppContextBaseDirectory()
        {
            PathUtility.GetApplicationBaseDirectory().Should().Be(AppContext.BaseDirectory);
        }

        [Fact]
        public void GetApplicationRelativePath_CombinesWithBaseDirectory()
        {
            PathUtility.GetApplicationRelativePath("settings.json")
                .Should().Be(Path.Combine(Base, "settings.json"));
        }

        [Theory]
        [InlineData(StandardDirectory.Data, "data")]
        [InlineData(StandardDirectory.Logs, "logs")]
        [InlineData(StandardDirectory.Config, "config")]
        [InlineData(StandardDirectory.Temp, "temp")]
        public void GetDirectory_WithoutConfiguredPath_UsesStandardFolderName(StandardDirectory directory, string folder)
        {
            PathUtility.GetDirectory(directory).Should().Be(Path.Combine(Base, folder));
        }

        [Fact]
        public void GetDirectory_WithConfiguredPath_ReturnsConfiguredPath()
        {
            var configured = Path.Combine(Path.GetTempPath(), "custom-data");

            PathUtility.GetDirectory(StandardDirectory.Data, configured).Should().Be(configured);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public void GetDirectory_WithBlankConfiguredPath_FallsBackToStandardFolder(string blank)
        {
            PathUtility.GetDirectory(StandardDirectory.Data, blank).Should().Be(Path.Combine(Base, "data"));
        }

        [Fact]
        public void GetDataDirectory_WithNull_ReturnsDataFolder()
        {
            PathUtility.GetDataDirectory(null).Should().Be(Path.Combine(Base, "data"));
        }

        [Fact]
        public void GetDataDirectory_WithConfiguredPath_ReturnsConfiguredPath()
        {
            PathUtility.GetDataDirectory("D:/fraud-data").Should().Be("D:/fraud-data");
        }

        [Fact]
        public void GetLogsConfigAndTempDirectories_ReturnTheirStandardFolders()
        {
            PathUtility.GetLogsDirectory().Should().Be(Path.Combine(Base, "logs"));
            PathUtility.GetConfigDirectory().Should().Be(Path.Combine(Base, "config"));
            PathUtility.GetTempDirectory().Should().Be(Path.Combine(Base, "temp"));
        }

        [Fact]
        public void EnsureDirectoryExists_CreatesMissingDirectoryAndReturnsIt()
        {
            var directory = Path.Combine(Path.GetTempPath(), "pathutility-tests-" + Guid.NewGuid());
            try
            {
                PathUtility.EnsureDirectoryExists(directory).Should().Be(directory);
                Directory.Exists(directory).Should().BeTrue();
            }
            finally
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void EnsureDirectoryExists_WhenDirectoryAlreadyExists_DoesNotThrow()
        {
            var directory = Path.Combine(Path.GetTempPath(), "pathutility-tests-" + Guid.NewGuid());
            Directory.CreateDirectory(directory);
            try
            {
                var act = () => PathUtility.EnsureDirectoryExists(directory);

                act.Should().NotThrow();
                Directory.Exists(directory).Should().BeTrue();
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void GetXmlDocumentationPath_WhenFileIsMissing_ReturnsNull()
        {
            PathUtility.GetXmlDocumentationPath("assembly-that-does-not-exist").Should().BeNull();
        }
    }
}
