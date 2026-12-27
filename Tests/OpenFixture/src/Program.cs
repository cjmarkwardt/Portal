namespace Markwardt.Portal.OpenFixture;

/// <summary>
/// Runs the module by itself.
/// </summary>
internal static class Program
{
    /// <summary>Runs the module.</summary>
    public static Task Main(string[] args)
        => PortalModule.Run<OpenModule>(args);
}
