using FluentAssertions;
using fraud_poc_project.Utilities;
using Xunit;

namespace fraud_poc_project.Tests.Utilities
{
    /// <summary>
    /// GetXmlDocumentationPath returns the path only when the documentation file exists.
    /// </summary>
    public class PathUtilityXmlDocTests
    {
        [Fact]
        public void GetXmlDocumentationPath_WhenFileExists_ReturnsItsPath()
        {
            var assemblyName = "pathutility-xmldoc-" + Guid.NewGuid();
            var expected = PathUtility.GetApplicationRelativePath(assemblyName + ".xml");
            File.WriteAllText(expected, "<doc/>");
            try
            {
                PathUtility.GetXmlDocumentationPath(assemblyName).Should().Be(expected);
            }
            finally
            {
                File.Delete(expected);
            }
        }
    }
}
