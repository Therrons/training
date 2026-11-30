using System.Diagnostics.CodeAnalysis;
﻿using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using System.IO;

namespace fraud_poc_project.Configuration
{
    /// <summary>
    /// Loads the application configuration sources for the web host.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public static class ApplicationConfiguration
    {
        /// <summary>
        /// Adds the appsettings, environment-specific appsettings and environment variable sources to the builder configuration.
        /// </summary>
        public static void AddConfigurations(this WebApplicationBuilder builder)
        {
            builder.Configuration.SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
                .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName.ToUpper()}.json", optional: true, reloadOnChange: true)
                .AddEnvironmentVariables();
        }
    }
}
