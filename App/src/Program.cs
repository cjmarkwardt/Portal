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

        // A module may have left threads running, which would keep the process alive: after a test-load, or when the
        // portal is to be started anew.
        System.Environment.Exit(code);
        return code;
    }
}
