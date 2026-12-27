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

    /// <summary>Copies a folder with everything in it.</summary>
    /// <param name="from">The folder.</param>
    /// <param name="to">The copy.</param>
    public static void Copy(string from, string to)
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
            File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)), true);
        }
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
}
