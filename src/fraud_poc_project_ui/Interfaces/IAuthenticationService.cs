using fraud_poc_project.Security;

namespace fraud_poc_project.Interfaces
{
    public interface IAuthenticationService
    {
        /// <summary>
        /// Returns the policy of the matching API credential, or null when none match.
        /// </summary>
        AppPolicies? Authenticate(string username, string password);
    }
}
