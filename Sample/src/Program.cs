namespace Markwardt.Portal.Sample;

/// <summary>
/// Runs the module by itself; inside the portal this is not used.
/// </summary>
internal static class Program
{
    /// <summary>Runs the module.</summary>
    public static Task Main(string[] args)
        => PortalModule.Run<SampleModule>(args);
}
