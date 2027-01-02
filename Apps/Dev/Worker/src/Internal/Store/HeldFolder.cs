namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A folder that is not removed while something reads it.
/// </summary>
internal interface IHeldFolder : IDisposable
{
    /// <summary>Gets the folder.</summary>
    string Folder { get; }
}

/// <inheritdoc />
/// <param name="folder">The folder.</param>
/// <param name="release">Lets go of it.</param>
internal sealed class HeldFolder(string folder, Action release) : IHeldFolder
{
    private int isReleased;

    /// <inheritdoc />
    public string Folder => folder;

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref isReleased, 1) == 0)
        {
            release();
        }
    }
}
