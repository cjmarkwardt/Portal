namespace Markwardt.Portal.Fixture;

/// <summary>
/// Runs the module by itself.
/// </summary>
internal static class Program
{
    /// <summary>Runs the module.</summary>
    public static Task Main(string[] args)
        => PortalModule.Run<FixtureModule>(args);
}
