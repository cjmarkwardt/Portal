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
/// <param name="release">Gives it back.</param>
internal sealed class Copy(string folder, Action release) : ICopy
{
    private bool isReleased;

    /// <inheritdoc />
    public string Folder => folder;

    /// <inheritdoc />
    public void Dispose()
    {
        if (!isReleased)
        {
            isReleased = true;
            release();
        }
    }
}
