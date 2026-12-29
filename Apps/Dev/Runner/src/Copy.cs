namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// A local copy held by one job.
/// </summary>
internal interface ICopy : IDisposable
{
    /// <summary>Gets the folder with one folder for each product.</summary>
    string Folder { get; }

    /// <summary>Gives the copy up at once and keeps no folder of it, only contents that can serve again.</summary>
    void Discard();
}

/// <inheritdoc />
/// <param name="folder">The folder.</param>
/// <param name="release">Gives it back, told whether the folder is to go.</param>
internal sealed class Copy(string folder, Action<bool> release) : ICopy
{
    private bool isReleased;

    /// <inheritdoc />
    public string Folder => folder;

    /// <inheritdoc />
    public void Discard()
        => Release(true);

    /// <inheritdoc />
    public void Dispose()
        => Release(false);

    private void Release(bool isDiscarded)
    {
        if (!isReleased)
        {
            isReleased = true;
            release(isDiscarded);
        }
    }
}
