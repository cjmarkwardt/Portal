namespace Markwardt.Portal.Tests;

/// <summary>
/// The sample and fixture modules, published once to be offered as releases.
/// </summary>
internal static class Published
{
    private static readonly SemaphoreSlim publishing = new(1, 1);

    private static readonly Dictionary<string, byte[]> modules = [];

    /// <summary>Gets the module of the sample.</summary>
    public static Task<byte[]> Sample()
        => Module(Path.Combine("Sample", "Sample.csproj"));

    /// <summary>Gets the Dev module.</summary>
    public static Task<byte[]> Dev()
        => Module(Path.Combine("Apps", "Dev", "Dev.csproj"));

    /// <summary>Gets the module of the open fixture, which has a worker.</summary>
    public static Task<byte[]> Open()
        => Module(Path.Combine("Tests", "OpenFixture", "OpenFixture.csproj"));

    /// <summary>Gets the module of the fixture, told to be <c>fine</c>, to fail to <c>load</c> or to fail to <c>start</c>.</summary>
    public static async Task<byte[]> Fixture(string behavior = "fine")
    {
        byte[] module = [.. await Module(Path.Combine("Tests", "Fixture", "Fixture.csproj"))];

        // The settings file is packed as it is, so another word of the same length takes the place of the one in it.
        int at = module.AsSpan().IndexOf("\"fine \""u8);
        Encoding.ASCII.GetBytes($"\"{behavior.PadRight(5)}\"").CopyTo(module, at);
        return module;
    }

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

    private static async Task<byte[]> Module(string project)
    {
        await publishing.WaitAsync();
        try
        {
            if (!modules.TryGetValue(project, out byte[]? module))
            {
                using TempFolder output = new();
                string root = Root();
                ProcessStartInfo start = new("dotnet", ["publish", Path.Combine(root, project), "-c", "Release", "-o", output.Path, "--disable-build-servers"]) { RedirectStandardOutput = true, WorkingDirectory = root };
                using Process process = Process.Start(start)!;
                string log = await process.StandardOutput.ReadToEndAsync();
                await process.WaitForExitAsync();
                module = modules[project] = process.ExitCode == 0
                    ? await File.ReadAllBytesAsync(output.File(PortalProtocol.PackageAsset))
                    : throw new InvalidOperationException($"{project} did not publish:\n{log}");
            }

            return module;
        }
        finally
        {
            publishing.Release();
        }
    }
}
