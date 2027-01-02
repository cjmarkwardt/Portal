namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Shorthands for folders.
/// </summary>
internal static class Folders
{
    /// <summary>Deletes a folder that may not be there, with the read-only files git keeps, which Windows would hold on to.</summary>
    /// <param name="folder">The folder.</param>
    public static void Delete(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                if (File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }
            }
        }

        Directory.Delete(folder, true);
    }
}
