using fraud_poc_project_buss.Exceptions;
using System;

namespace fraud_poc_project.Exceptions
{
    /// <summary>
    /// Thrown when authentication/JWT operations fail
    /// </summary>
    public class AuthenticationException : FraudDetectionException
    {
        /// <summary>
        /// Initialises the exception with a message.
        /// </summary>
        public AuthenticationException(string message) : base(message) { }

        /// <summary>
        /// Initialises the exception with a message and an inner exception.
        /// </summary>
        public AuthenticationException(string message, Exception innerException)
            : base(message, innerException) { }
    }
}
