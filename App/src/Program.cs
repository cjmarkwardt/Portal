namespace Markwardt.Portal;

/// <summary>
/// The entry point.
/// </summary>
internal static class Program
{
    /// <summary>Runs the command given.</summary>
    public static async Task<int> Main(string[] args)
    {
        int code = await new Cli(Console.In, Console.Out, !Console.IsInputRedirected).Run(args);

        // A module that was test-loaded may have left threads running, which would keep the process alive.
        if (args is [{ } command, ..] && command == ModuleCheck.Command)
        {
            System.Environment.Exit(code);
        }

        return code;
    }
}
