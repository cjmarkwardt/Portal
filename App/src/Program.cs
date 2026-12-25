namespace Markwardt.Portal;

/// <summary>
/// The entry point.
/// </summary>
internal static class Program
{
    /// <summary>Runs the command given.</summary>
    public static Task<int> Main(string[] args)
        => new Cli(Console.In, Console.Out, !Console.IsInputRedirected).Run(args);
}
