namespace Markwardt.Portal.Dev;

/// <summary>Checks of paths that come from outside.</summary>
internal static class Paths
{
    /// <summary>Whether a relative path stays inside its folder and keeps out of git's own.</summary>
    /// <param name="path">The path with forward slashes.</param>
    /// <returns>Whether it is safe.</returns>
    public static bool IsSafe(string path)
        => path.Length is > 0 and < 1000 && !Path.IsPathRooted(path) && !path.Contains('\\') && !path.Contains('\0')
            && path.Split('/').All(part => part.Length > 0 && part is not "." and not ".." && !part.Equals(".git", StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a folder is another or inside it.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="parent">The other.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsWithin(string folder, string parent)
    {
        string inner = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        string outer = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent));
        return inner == outer || inner.StartsWith(outer + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    /// <summary>Deletes a folder that may not be there.</summary>
    /// <param name="folder">The folder.</param>
    public static void Delete(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>Copies a folder's content into another, sharing files that an earlier copy already has.</summary>
    /// <param name="from">The folder, which need not be there.</param>
    /// <param name="to">The destination.</param>
    /// <param name="previous">An earlier copy of the folder, whose files of the same size and time are linked to where the drive can.</param>
    public static void Copy(string from, string to, string? previous = null)
    {
        if (!Directory.Exists(from))
        {
            return;
        }

        Directory.CreateDirectory(to);
        foreach (string folder in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, folder)));
        }

        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(from, file);
            string target = Path.Combine(to, relative);
            if (previous is not null && new FileInfo(Path.Combine(previous, relative)) is { Exists: true } earlier
                && earlier.Length == new FileInfo(file).Length && earlier.LastWriteTimeUtc == File.GetLastWriteTimeUtc(file)
                && Link(earlier.FullName, target))
            {
                continue;
            }

            File.Copy(file, target, true);
        }
    }

    /// <summary>
    /// Makes one file another name of an existing one, taking the place of what is there. A linked file is never written
    /// over, since that would change the other too.
    /// </summary>
    /// <param name="existing">The file to share.</param>
    /// <param name="target">The new name.</param>
    /// <returns>Whether it was linked; a drive may not be able to.</returns>
    public static bool Link(string existing, string target)
    {
        string made = $"{target}.link";
        File.Delete(made);
        if (CreateLink(existing, made) != 0)
        {
            return false;
        }

        File.Move(made, target, true);

        // Renaming one name of a file onto another of it does nothing, which leaves the made one.
        File.Delete(made);
        return true;
    }

    /// <summary>The checksum of a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellation">Cancels the read.</param>
    /// <returns>SHA-256 in hexadecimal.</returns>
    public static async Task<string> Sha256(string file, CancellationToken cancellation = default)
    {
        await using FileStream stream = File.OpenRead(file);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellation));
    }

    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    private static extern int CreateLink(string existing, string target);
}
