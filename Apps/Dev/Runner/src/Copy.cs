namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// A local copy held by one job.
/// </summary>
internal interface ICopy : IDisposable
{
    /// <summary>Gets the folder with one folder for each product.</summary>
    string Folder { get; }
}

/// <inheritdoc />
/// <param name="folder">The folder.</param>
/// <param name="gate">What holds it, released when done.</param>
internal sealed class Copy(string folder, SemaphoreSlim gate) : ICopy
{
    /// <inheritdoc />
    public string Folder => folder;

    /// <inheritdoc />
    public void Dispose()
        => gate.Release();
}
