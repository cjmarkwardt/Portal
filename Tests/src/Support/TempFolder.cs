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
    {
        // A test may leave read-only folders, which cannot be emptied as they are.
        EnumerationOptions everything = new() { AttributesToSkip = 0, RecurseSubdirectories = false };
        Stack<DirectoryInfo> folders = new([new DirectoryInfo(Path)]);
        while (folders.TryPop(out DirectoryInfo? folder))
        {
            folder.UnixFileMode |= UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            foreach (DirectoryInfo child in folder.EnumerateDirectories("*", everything).Where(child => child.LinkTarget is null))
            {
                folders.Push(child);
            }
        }

        Directory.Delete(Path, true);
    }
}
