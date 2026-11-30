using System;

namespace fraud_poc_project.CustomAttributes
{
    /// <summary>
    /// Marks a controller or action whose input is validated for cross-site scripting.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public class ValidateXssAttribute : Attribute { }
}
