using fraud_poc_project.Controllers;
using fraud_poc_project.Interfaces;
using fraud_poc_project.Kafka.Consumer;
using fraud_poc_project.Security;
using fraud_poc_project.Services;
using fraud_poc_project.Settings;
using fraud_poc_project_buss;
using fraud_poc_project_buss.Helper;
using fraud_poc_project_buss.Interfaces;
using fraud_poc_project_buss.Models.Database;
using fraud_poc_project_buss.Models.Settings;
using fraud_poc_project_buss.Service;
using fraud_poc_project_repo;
using fraud_poc_project_repo.Interfaces;
using fraud_poc_project_repo.Kafka;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Polly;
using Polly.Retry;
using System;
using System.Collections.Generic;
using System.Text;

namespace fraud_poc_project.Configuration
{
    public static class ServiceConfiguration
    {
        private static Environment_Variables envVariables = null!;

        public static void AddServices_AddDI(this WebApplicationBuilder builder)
        {
            envVariables = new Environment_Variables().Get_Environment_Values(builder);

            RegisterAppSettings(builder);

            var connectionString = BuildDatabaseConnectionString(builder);
            RegisterDatabaseAccess(builder, connectionString);
            RegisterFraudRules(builder);
            RegisterTestOnlyControllers(builder);
            RegisterRetryPipeline(builder);
            RegisterAuthentication(builder);
            RegisterJwt(builder);
            RegisterMetrics(builder);
            RegisterKafka(builder);
            SetupDatabase(builder);
        }

        private static void RegisterRetryPipeline(WebApplicationBuilder builder)
        {
            var resilienceSettings = builder.Configuration.GetSection("ResiliencePipeLineSettings").Get<ResiliencePipeLineSettings>()
                ?? throw new InvalidOperationException("ResiliencePipeLineSettings section is missing from configuration.");

            builder.Services.AddResiliencePipeline("exception", x =>
            {
                x.AddRetry(
                    new RetryStrategyOptions
                    {
                        BackoffType = DelayBackoffType.Exponential,
                        Delay = TimeSpan.FromMilliseconds(resilienceSettings.DelayCount),
                        MaxRetryAttempts = resilienceSettings.RetryCount,
                        UseJitter = true,
                        ShouldHandle = new PredicateBuilder().Handle<Exception>()
                    }).AddTimeout(TimeSpan.FromSeconds(resilienceSettings.TimeoutValue));
            });
        }

        private static void RegisterAppSettings(WebApplicationBuilder builder)
        {
            builder.Services.AddAndValidateOptions<AppSettings>("AppSettings");
            builder.Services.AddAndValidateOptions<Database>("Database");
        }

        #region Database Operations
        private static string BuildDatabaseConnectionString(WebApplicationBuilder builder)
        {
            // Local and Rancher Desktop connections run without SSL. Every other environment requires SSL.
            var isLocal = builder.Environment.EnvironmentName.Contains("loc", StringComparison.InvariantCultureIgnoreCase);
            var isRancher = builder.Environment.EnvironmentName.Equals("RELEASE", StringComparison.InvariantCultureIgnoreCase);

            var connectionString = new StringBuilder();
            connectionString.Append($"Server={envVariables.DBHost};");
            connectionString.Append($"Database={envVariables.DBName};");
            connectionString.Append($"User Id={envVariables.DBUsername};");
            connectionString.Append($"Password={envVariables.DBPassword};");
            connectionString.Append($"Pooling=true;");
            connectionString.Append($"Connection Lifetime=0;");

            connectionString.Append(SslModeFor(isLocal, isRancher));
            connectionString.Append("Trust Server Certificate = true;");

            var result = connectionString.ToString();
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:PostgreSQL"] = result
            });

            return result;
        }

        private static void RegisterDatabaseAccess(WebApplicationBuilder builder, string connectionString)
        {
            builder.Services.AddScoped<IFraudRepository, FraudRepository>();
            builder.Services.AddScoped<IConfiguration>(p => builder.Configuration);
        }

        /// <summary>
        /// SSL is turned off only for local and Rancher Desktop connections. Every other environment requires it.
        /// </summary>
        public static string SslModeFor(bool isLocal, bool isRancher) =>
            (isLocal || isRancher) ? "SSLMode=Disable;" : "SSLMode=Require;";

        /// <summary>
        /// Returns true when the configuration asks for the database to be created on startup ("yes" or "true", any case).
        /// </summary>
        public static bool ShouldCreateDatabase(string? flag)
        {
            var value = flag?.ToLowerInvariant();
            return value == "yes" || value == "true";
        }

        private static void SetupDatabase(WebApplicationBuilder builder)
        {
            if (ShouldCreateDatabase(builder.Configuration["Database:CreateDatabaseOnStartup"]))
            {
                builder.Services.ConfigureDatabaseServices(builder, builder.Configuration);
            }
        }
        #endregion

        private static void RegisterFraudRules(WebApplicationBuilder builder)
        {
            builder.Services.AddAndValidateOptions<FraudRulesSettings>("FraudRules");

            builder.Services
                .AddSingleton<IFraudRule, HighAmountRule>()
                .AddSingleton<IFraudRule, ForeignCnpRule>()
                .AddSingleton<IFraudRule, AtmWithdrawalLimitRule>()
                .AddSingleton<IFraudRule, HighRiskMerchantCategoryRule>()
                .AddSingleton<IFraudRule, RoundAmountRule>();

            // Register the fraud evaluation service
            builder.Services
                .AddSingleton<IFraudEvaluationService, FraudEvaluationService>();
        }

        private static void RegisterKafka(WebApplicationBuilder builder)
        {
            builder.Services.AddKafkaConfigurations(builder.Configuration, envVariables)
               .KafkaSetupTopics();

            builder.Services.AddSingleton<IFraudProducer, FraudProducer>();
            builder.Services.AddSingleton<FraudConsumer>();
            builder.Services.AddHostedService(sp => sp.GetRequiredService<FraudConsumer>());
        }

        private static void RegisterAuthentication(WebApplicationBuilder builder)
        {
            builder.Services.AddScoped<IAuthenticationService, AuthenticationService>();

            builder.Services.Configure<LoginSecuritySettings>(builder.Configuration.GetSection("LoginSecuritySettings"));
            builder.Services.AddSingleton<ILoginAttemptTracker, LoginAttemptTracker>();
        }

        private static void RegisterJwt(WebApplicationBuilder builder)
        {
            builder.Services.AddScoped<IJwtService, JwtService>();

            var jwtSettings = builder.Configuration.GetSection("JwtSettings");
            var secret = ValidateJwtSecret(jwtSettings["Secret"]);

            var key = System.Text.Encoding.ASCII.GetBytes(secret);

            builder.Services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = "Bearer";
                options.DefaultChallengeScheme = "Bearer";
            })
            .AddJwtBearer("Bearer", options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(key),
                    ValidateIssuer = true,
                    ValidIssuer = jwtSettings["Issuer"],
                    ValidateAudience = true,
                    ValidAudience = jwtSettings["Audience"],
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero
                };
            });

            builder.Services.AddAuthorization(options =>
            {
                options.AddPolicy(nameof(AppPolicies.Analyst), policy => policy.RequireRole(AppRoles.Analyst));
                options.AddPolicy(nameof(AppPolicies.Admin), policy => policy.RequireRole(AppRoles.Admin));
                // RequireRole with several roles is satisfied by any one of them.
                options.AddPolicy(nameof(AppPolicies.AnalystOrAdmin), policy => policy.RequireRole(AppRoles.Analyst, AppRoles.Admin));
            });
        }

        /// <summary>
        /// Returns the JWT signing key if it is usable. Refuses a missing, short or placeholder key:
        /// a key that is public or guessable lets anyone forge tokens.
        /// </summary>
        public static string ValidateJwtSecret(string? secret)
        {
            if (string.IsNullOrWhiteSpace(secret) || secret.Length < 32 || secret.StartsWith("your-super-duper", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("JwtSettings:Secret must be set to at least 32 characters. Supply it through the JwtSettings__Secret environment variable.");

            return secret;
        }

        private static void RegisterTestOnlyControllers(WebApplicationBuilder builder)
        {
            if (ExtensionsHelper.IsDebugMode)
            {
#if DEBUG
                builder.Services.AddTransient<LoadSimulatorController>();
#endif
                builder.Services.AddTransient<FraudController>();
            }
        }

        private static void RegisterMetrics(WebApplicationBuilder builder)
        {
            builder.Services.AddSingleton<IMetricsService, MetricsService>();
            builder.Services.AddHttpClient();
        }
    }
}
