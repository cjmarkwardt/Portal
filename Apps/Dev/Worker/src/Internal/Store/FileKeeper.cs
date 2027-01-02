namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Puts files of this computer in a second place, where each is only ever there whole.
/// </summary>
internal interface IFileKeeper
{
    /// <summary>
    /// Has a file whose name says what it holds in another place too, doing nothing when it is there already.
    /// </summary>
    /// <param name="source">The file.</param>
    /// <param name="target">The other place.</param>
    /// <param name="shared">Where the same file may be already, to link to where the drive can.</param>
    void Keep(string source, string target, string? shared = null);

    /// <summary>Copies a file over whatever is in the other place, never into it, as that may be shared.</summary>
    /// <param name="source">The file.</param>
    /// <param name="target">The other place.</param>
    void Copy(string source, string target);
}

/// <inheritdoc />
internal sealed class FileKeeper : IFileKeeper
{
    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    private static extern int Link([MarshalAs(UnmanagedType.LPUTF8Str)] string existing, [MarshalAs(UnmanagedType.LPUTF8Str)] string target);

    /// <inheritdoc />
    public void Keep(string source, string target, string? shared = null)
    {
        long size = new FileInfo(source).Length;

        if (IsThere(target, size))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);

        if (shared is null || !IsThere(shared, size) || Link(shared, target) != 0)
        {
            Copy(source, target);
        }
    }

    /// <inheritdoc />
    public void Copy(string source, string target)
    {
        string partial = $"{target}.partial";

        // One left by a copy cut off may not be writable.
        File.Delete(partial);
        File.Copy(source, partial);
        File.Move(partial, target, true);
    }

    private bool IsThere(string file, long size)
        => new FileInfo(file) is { Exists: true } found && found.Length == size;
}
