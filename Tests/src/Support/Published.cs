namespace Markwardt.Portal.Tests;

/// <summary>
/// The fixture modules, offered to a portal as built-in ones are, and where the repository is.
/// </summary>
internal static class Published
{
    /// <summary>Gets the module that does what tests ask of it.</summary>
    public static BuiltInModule Fixture() => Read("Fixture");

    /// <summary>Gets the open module, which has a worker.</summary>
    public static BuiltInModule Open() => Read("OpenFixture");

    /// <summary>Gets a catalog of both.</summary>
    public static ModuleCatalog Fixtures()
        => new([Fixture(), Open()]);

    /// <summary>Gets where the repository is.</summary>
    public static string Root()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Portal.slnx")))
        {
            root = Path.GetDirectoryName(root.TrimEnd('/')) ?? throw new InvalidOperationException("The solution was not found.");
        }

        return root;
    }

    private static BuiltInModule Read(string assembly)
        => BuiltInModule.Read(Assembly.Load(new AssemblyName(assembly)));
}
