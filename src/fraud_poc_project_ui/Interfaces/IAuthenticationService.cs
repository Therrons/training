namespace fraud_poc_project.Interfaces
{
    /// <summary>
    /// Validates API login credentials.
    /// </summary>
    public interface IAuthenticationService
    {
        /// <summary>
        /// Returns true when the username and password match the configured API credentials.
        /// </summary>
        bool ValidateCredentials(string username, string password);
    }
}
