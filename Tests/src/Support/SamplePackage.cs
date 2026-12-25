namespace Markwardt.Portal.Tests;

/// <summary>
/// The sample app published once, to be packaged as releases.
/// </summary>
internal static class SamplePackage
{
    private static readonly Lazy<Task<IReadOnlyDictionary<string, byte[]>>> published = new(Publish);

    /// <summary>Gets the files of the published app.</summary>
    public static async Task<Dictionary<string, byte[]>> Files()
        => new(await published.Value);

    private static async Task<IReadOnlyDictionary<string, byte[]>> Publish()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Portal.slnx")))
        {
            root = Path.GetDirectoryName(root.TrimEnd('/')) ?? throw new InvalidOperationException("The solution was not found.");
        }

        using TempFolder output = new();
        ProcessStartInfo start = new("dotnet", ["publish", Path.Combine(root, "Sample", "Sample.csproj"), "-c", "Release", "-o", output.Path, "--disable-build-servers"]) { RedirectStandardOutput = true, WorkingDirectory = root };
        using Process process = Process.Start(start)!;
        string log = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return process.ExitCode == 0
            ? Directory.GetFiles(output.Path, "*", SearchOption.AllDirectories).ToDictionary(file => Path.GetRelativePath(output.Path, file), File.ReadAllBytes)
            : throw new InvalidOperationException($"The sample app did not publish:\n{log}");
    }
}
