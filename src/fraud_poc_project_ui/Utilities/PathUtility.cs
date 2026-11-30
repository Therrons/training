using System;
using System.IO;

namespace fraud_poc_project.Utilities
{
    /// <summary>Standard application folders that PathUtility can resolve.</summary>
    public enum StandardDirectory
    {
        /// <summary>Application data folder.</summary>
        Data,
        /// <summary>Application log folder.</summary>
        Logs,
        /// <summary>Application configuration folder.</summary>
        Config,
        /// <summary>Temporary files folder.</summary>
        Temp
    }

    /// <summary>Helpers for resolving and creating application folder paths.</summary>
    public static class PathUtility
    {
        /// <summary>Returns the folder the application is running from.</summary>
        public static string GetApplicationBaseDirectory()
        {
            return AppContext.BaseDirectory;
        }

        /// <summary>Combines a relative path with the application base directory.</summary>
        public static string GetApplicationRelativePath(string relativePath)
        {
            return Path.Combine(GetApplicationBaseDirectory(), relativePath);
        }

        /// <summary>Returns the configured path if one is given, otherwise the standard folder under the application directory.</summary>
        public static string GetDirectory(StandardDirectory directory, string? configuredPath = null)
        {
            if (!string.IsNullOrWhiteSpace(configuredPath))
            {
                return configuredPath;
            }

            var directoryName = directory.ToString().ToLower();
            return GetApplicationRelativePath(directoryName);
        }

        /// <summary>Returns the data folder path, using the configured path when one is given.</summary>
        public static string GetDataDirectory(string? configuredPath = null)
        {
            return GetDirectory(StandardDirectory.Data, configuredPath);
        }

        /// <summary>Creates the directory if it does not exist and returns the same path.</summary>
        public static string EnsureDirectoryExists(string directory)
        {
            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            return directory;
        }
    }
}
