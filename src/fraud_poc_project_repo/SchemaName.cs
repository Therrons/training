using System.Text.RegularExpressions;

namespace fraud_poc_project_repo
{
    // The schema name is placed into SQL text (it cannot be a bind parameter), so it is
    // restricted to a plain identifier before it is used anywhere.
    public static class SchemaName
    {
        private static readonly Regex ValidIdentifier = new(@"^[a-z_][a-z0-9_]{0,62}$", RegexOptions.Compiled);

        public static string Validate(string? schema)
        {
            if (schema is null || !ValidIdentifier.IsMatch(schema))
                throw new InvalidOperationException(
                    "Database:DBSchema must be a lowercase identifier of 1-63 characters (letters, digits, underscore; not starting with a digit).");

            return schema;
        }

        // The schema as a quoted identifier, ready to put in front of an object name in SQL text.
        public static string Quote(string validatedSchema) => $"\"{validatedSchema}\"";
    }
}
