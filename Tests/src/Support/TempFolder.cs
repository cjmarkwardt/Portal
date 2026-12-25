namespace Markwardt.Portal.Tests;

/// <summary>
/// A folder that goes away with the test.
/// </summary>
internal sealed class TempFolder : IDisposable
{
    /// <summary>Gets the path, short enough for unix sockets below it.</summary>
    public string Path { get; } = Directory.CreateTempSubdirectory("pt-").FullName;

    /// <summary>Gets the path of something inside.</summary>
    public string File(string name)
        => System.IO.Path.Combine(Path, name);

    /// <inheritdoc />
    public void Dispose()
        => Directory.Delete(Path, true);
}
