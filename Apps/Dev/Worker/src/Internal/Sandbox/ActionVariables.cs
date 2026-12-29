namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The variables a script is told things by.
/// </summary>
internal static class ActionVariables
{
    extension(ActionRun run)
    {
        /// <summary>The variables of a run.</summary>
        /// <param name="output">Where the script sees the folder for files.</param>
        /// <returns>The variables, without the secrets.</returns>
        public Dictionary<string, string> Variables(string output)
            => new()
            {
                ["DEV_VERSION"] = run.Version,
                ["DEV_REBUILD"] = run.IsRebuild ? "1" : "",
                ["DEV_OUTPUT"] = output
            };
    }
}
