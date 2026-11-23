namespace fraud_poc_project_buss.Models
{
    public enum AuthenticationRoles
    {
        Admin = 1,
        Analyst = 2,
        Tester = 3
    }

    // Role lists for [Authorize(Roles = ...)]. Built from the enum, so a renamed role fails to compile
    // instead of silently locking an endpoint.
    public static class AuthorizedRoles
    {
        public const string AnalystOrAdmin = nameof(AuthenticationRoles.Analyst) + "," + nameof(AuthenticationRoles.Admin);
        public const string AnalystOrTester = nameof(AuthenticationRoles.Analyst) + "," + nameof(AuthenticationRoles.Tester);
    }
}
