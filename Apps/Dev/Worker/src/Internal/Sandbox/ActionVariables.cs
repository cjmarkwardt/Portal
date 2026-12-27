namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The variables a script is told things by.
/// </summary>
internal static class ActionVariables
{
    extension(ActionRun run)
    {
        /// <summary>The variables of a run.</summary>
        /// <param name="folder">Where the script sees the folder holding the product and what it uses.</param>
        /// <param name="output">Where the script sees the folder for files.</param>
        /// <returns>The variables, without the secrets.</returns>
        public Dictionary<string, string> Variables(string folder, string output)
        {
            Dictionary<string, string> variables = new()
            {
                ["DEV_PRODUCT"] = run.Name,
                ["DEV_LINE"] = run.LineName,
                ["DEV_VERSION"] = run.Version,
                ["DEV_REBUILD"] = run.IsRebuild ? "1" : "",
                ["DEV_OUTPUT"] = output,
                ["DEV_USES"] = JsonSerializer.Serialize(run.Uses.ToDictionary(name => name, name => $"{folder}/{name}"))
            };

            foreach (string name in run.Uses)
            {
                variables[$"DEV_USE_{string.Concat(name.Select(item => char.IsAsciiLetterOrDigit(item) ? char.ToUpperInvariant(item) : '_'))}"] = $"{folder}/{name}";
            }

            return variables;
        }
    }
}
