
using fraud_poc_project.Interfaces;
using fraud_poc_project.Security;
using fraud_poc_project_buss.Helper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace fraud_poc_project.Services
{
    public class JwtService : IJwtService
    {
        private readonly IAuthenticationService _authService;
        private readonly IConfiguration _configuration;
        private readonly ILogger<JwtService> _logger;
        private readonly string _secret;
        private readonly string _issuer;
        private readonly string _audience;
        private readonly int _expirationMinutes = 60;

        public int ExpirationMinutes => _expirationMinutes;

        public JwtService(
            IConfiguration configuration,
            IAuthenticationService authService,
            ILogger<JwtService> logger)
        {
            _configuration = configuration;
            _authService = authService;
            _logger = logger;

            var jwtSettings = _configuration.GetSection("JwtSettings");
            _secret = jwtSettings["Secret"] ?? throw new InvalidOperationException("JWT Secret not configured");
            _issuer = jwtSettings["Issuer"] ?? "fraud-poc-api";
            _audience = jwtSettings["Audience"] ?? "fraud-poc-api-client";
            _expirationMinutes = int.Parse(jwtSettings["ExpirationMinutes"] ?? "60");

            _logger.LogInformationOnly("JwtService initialized with issuer: {Issuer}, audience: {Audience}", _issuer, _audience);
        }

        public (string token, DateTime validFrom, DateTime validTo)? GenerateToken(string username, string password)
        {
            var policy = _authService.Authenticate(username, password);
            if (policy is null)
            {
                _logger.LogWarning("Token generation failed: invalid credentials for username {Username}", username);
                return null;
            }

            var token = GenerateToken(username, policy.Value);
            _logger.LogInformationOnly("JWT token generated successfully for username: {Username} with policy {Policy}", username, policy.Value);
            return token;
        }

        /// <summary>
        /// Maps an API policy to the role claims in the token. AnalystOrAdmin is granted both roles,
        /// so a token for it satisfies the Analyst, Admin and AnalystOrAdmin policies.
        /// </summary>
        public static IReadOnlyList<string> RolesFor(AppPolicies policy) => policy switch
        {
            AppPolicies.Analyst => new[] { AppRoles.Analyst },
            AppPolicies.Admin => new[] { AppRoles.Admin },
            AppPolicies.AnalystOrAdmin => new[] { AppRoles.Analyst, AppRoles.Admin },
            _ => throw new ArgumentOutOfRangeException(nameof(policy), policy, "Unknown API policy.")
        };

        private (string token, DateTime validFrom, DateTime validTo) GenerateToken(string username, AppPolicies policy)
        {
            var tokenHandler = new JwtSecurityTokenHandler();
            var key = Encoding.ASCII.GetBytes(_secret);

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, username),
                new Claim(ClaimTypes.Name, username)
            };
            foreach (var role in RolesFor(policy))
            {
                claims.Add(new Claim(ClaimTypes.Role, role));
            }

            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(claims),
                Expires = DateTime.UtcNow.AddMinutes(_expirationMinutes),
                Issuer = _issuer,
                Audience = _audience,
                SigningCredentials = new SigningCredentials(
                    new SymmetricSecurityKey(key),
                    SecurityAlgorithms.HmacSha256Signature)
            };

            var token = tokenHandler.CreateToken(tokenDescriptor);
            var localNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.Local);
            return (tokenHandler.WriteToken(token), localNow, localNow.AddMinutes(_expirationMinutes));
        }
    }
}
