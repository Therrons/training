using fraud_poc_project.Configuration;
using fraud_poc_project.Middleware;
using fraud_poc_project.Utilities;
using HealthChecks.Kubernetes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Swashbuckle.AspNetCore.SwaggerUI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading.Tasks;

public class Program
{
    private const string FileName = "input.txt";

    private static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.Console()
            .Enrich.FromLogContext()
            .ReadFrom.Configuration(builder.Configuration)
            .CreateLogger();

        builder.Services.AddSerilog();
        builder.Host.UseSerilog();

        builder.AddConfigurations();
        builder.ConfigureSecrets();
        builder.AddServices_AddDI();
        builder.AddCorsConfiguration();
        builder.AddRequestProtection();

        // Trust X-Forwarded-For / X-Forwarded-Proto only from configured proxies (e.g. Traefik).
        // With no KnownProxies configured, forwarded headers are ignored and the socket address is used.
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();

            foreach (var proxy in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").GetChildren())
            {
                if (IPAddress.TryParse(proxy.Value, out var proxyAddress))
                    options.KnownProxies.Add(proxyAddress);
            }
        });

        if (args != null && args.Length > 0)
            builder.Configuration.AddCommandLine(args);

        var configuredWriteDir = builder.Configuration["write-dir"] ?? Environment.GetEnvironmentVariable("write_dir");
        var writeDir = PathUtility.GetDataDirectory(configuredWriteDir);
        PathUtility.EnsureDirectoryExists(writeDir);

#if DEBUG
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string> { { "file_Path_Name", Path.Combine(writeDir, FileName) } });
#endif

        var isLocal = builder.Environment.EnvironmentName.Contains("loc", StringComparison.InvariantCultureIgnoreCase);

        builder.Services.AddControllers();
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddFraudHealthChecks();
        builder.Services.AddProblemDetails();

        // Release builds must list their host names in AllowedHosts; other environments accept any host
        var allowedHosts = TransportSecurity.ValidateAllowedHosts(
            TransportSecurity.IsRelease(builder.Environment.EnvironmentName),
            builder.Configuration["AllowedHosts"]);

        builder.Services.Configure<HostFilteringOptions>(options =>
        {
            options.AllowedHosts = allowedHosts;
        });

        // Validate idempotent producer config before startup (see KafkaIdempotence.cs)
        var kafKaProducerIdemPotence = builder.Configuration["KafkaSettings:ProducerSettings:EnableIdempotence"]?.ToLowerInvariant();
        if (kafKaProducerIdemPotence == "true") await builder.AddKafkaProducerIdempotence().ConfigureAwait(false);

        builder.ConfigureSwagger();
        var app = builder.Build();

        // Load roles and logins from the database; if this fails the configured credentials are used
        using (var scope = app.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<fraud_poc_project_buss.Interfaces.IFraudRepository>();
            var referenceData = app.Services.GetRequiredService<fraud_poc_project.Services.ReferenceDataCache>();
            await referenceData.LoadAsync(repository).ConfigureAwait(false);
        }

        app.UseForwardedHeaders();

        // Unhandled errors return a generic ProblemDetails body; the exception details stay in the logs
        app.UseExceptionHandler();
        app.UseMiddleware<SecurityHeadersMiddleware>(TransportSecurity.IsRelease(app.Environment.EnvironmentName));

        app.UseRouting();
        app.UseCors();

        // Rejects requests over the client's rate limit with 429, before authentication runs
        app.UseRateLimiter();

        // Add correlation ID middleware for distributed tracing
        app.UseCorrelationId();

        // XSS validation middleware - only on [ValidateXss] endpoints
        app.UseMiddleware<CheckForXssMiddleware>();

        app.UseAuthentication();
        app.UseAuthorization();
        // Swagger is not served in release builds
        if (TransportSecurity.IsSwaggerEnabled(TransportSecurity.IsRelease(app.Environment.EnvironmentName)))
        {
            app.UseSwagger();

            // Restrict Swagger UI submit methods in non-local environments
            if (!isLocal)
                app.UseSwaggerUI(settings => settings.SupportedSubmitMethods([SubmitMethod.Get, SubmitMethod.Post, SubmitMethod.Put]));
            else
                app.UseSwaggerUI(c => c.DefaultModelRendering(ModelRendering.Example));
        }

        app.ConfigureHealthChecks();

        app.MapControllers();

        if (!isLocal)
            app.Run("http://0.0.0.0:8083");
        else
            app.Run();
    }


}
