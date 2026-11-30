using System.Diagnostics.CodeAnalysis;
﻿using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using System.Collections.Generic;

namespace fraud_poc_project.Configuration
{
    /// <summary>
    /// Configures Swagger generation, including the JWT bearer security scheme for the API documentation.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public static class ConfigureSwaggerForRancher
    {
        /// <summary>
        /// Registers Swagger generation with the API description and the JWT bearer security scheme.
        /// </summary>
        public static void ConfigureSwagger(this WebApplicationBuilder builder)
        {
            builder.Services.AddSwaggerGen(c =>
            {
                c.SwaggerDoc("v1", new OpenApiInfo
                {
                    Title = "Fraud Detection API",
                    Version = "v1",
                    Description = "Consumes categorized transaction events from Kafka, applies fraud rules, stores results in PostgreSQL, and exposes them via this API.",
                    Contact = new OpenApiContact
                    {
                        Email = "centralisedsystems@capitecbank.co.za",
                        Name = "Centralised Systems"
                    }
                });

                // JWT Bearer security for Swagger
                c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    Description = "JWT Authorization header using the Bearer scheme. " +
                                  "Example: \"Authorization: Bearer {token}\"\n\n" +
                                  "Steps:\n" +
                                  "1. Call POST /api/fraud/login with username='XXX' and password='YYY'\n" +
                                  "2. Copy the token from the response\n" +
                                  "3. Click the Authorize button and paste the token (with or without 'Bearer ' prefix)\n" +
                                  "4. All subsequent requests will include the token in the Authorization header"
                });

                // Apply JWT security requirement to all endpoints
                c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
                });
            });
        }
    }
}
