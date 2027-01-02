namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// What an address of a file leads to, which may be a folder or nothing at all.
/// </summary>
internal sealed record FileFound
{
    /// <summary>Gets the file to show: the one named, or a folder's README.</summary>
    public string? File { get; init; }

    /// <summary>Gets the folder, when a folder was named.</summary>
    public string? Folder { get; init; }

    /// <summary>Gets a value indicating whether there is nothing of that name.</summary>
    public bool IsMissing { get; init; } = false;
}

/// <summary>
/// Finds files by their paths.
/// </summary>
internal static class FileLookup
{
    extension(IDevApi api)
    {
        /// <summary>Finds what a path leads to.</summary>
        /// <param name="target">The files.</param>
        /// <param name="path">The path.</param>
        /// <param name="cancellation">Ends the wait.</param>
        /// <returns>What it leads to.</returns>
        public async Task<FileFound> Locate(FileTarget target, string path, CancellationToken cancellation = default)
        {
            string parent = path.Contains('/', StringComparison.Ordinal) ? path[..path.LastIndexOf('/')] : string.Empty;
            FileList list = await api.Send(new ListFiles { Target = target, Path = parent }, cancellation);
            return list.Files.FirstOrDefault(entry => entry.Path == path) switch
            {
                { IsFolder: false } => new() { File = path },
                { } => new() { Folder = path, File = await api.Readme(target, path, cancellation) },
                _ => new() { IsMissing = true },
            };
        }

        /// <summary>Finds the README of a folder.</summary>
        /// <param name="target">The files.</param>
        /// <param name="folder">The folder, empty for the root.</param>
        /// <param name="cancellation">Ends the wait.</param>
        /// <returns>Its path, or null where the folder has none.</returns>
        public async Task<string?> Readme(FileTarget target, string folder, CancellationToken cancellation = default)
        {
            FileList list = await api.Send(new ListFiles { Target = target, Path = folder }, cancellation);
            IReadOnlyList<FileEntry> files = [.. list.Files.Where(entry => !entry.IsFolder)];
            FileEntry? found = files.FirstOrDefault(entry => entry.Name.Equals("README.md", StringComparison.OrdinalIgnoreCase))
                ?? files.FirstOrDefault(entry => entry.Name.Equals("README", StringComparison.OrdinalIgnoreCase) || entry.Name.StartsWith("README.", StringComparison.OrdinalIgnoreCase));
            return found?.Path;
        }
    }

    extension(FileTarget target)
    {
        /// <summary>Gets the query that names these files to the addresses that download them.</summary>
        public string Query
            => $"product={Uri.EscapeDataString(target.ProductId)}" + (target.LineId is { } line ? $"&line={Uri.EscapeDataString(line)}"
                : target.ReleaseId is { } release ? $"&release={Uri.EscapeDataString(release)}"
                : $"&change={Uri.EscapeDataString(target.ChangeId ?? string.Empty)}");
    }

    extension(NavigationManager navigation)
    {
        /// <summary>Gets the address of another file in the browser shown at the present address.</summary>
        /// <param name="path">The file or folder.</param>
        /// <param name="line">The line of it, when one is meant.</param>
        /// <param name="anchor">The heading of it, when one is meant.</param>
        /// <returns>The address, which keeps what else the present one says.</returns>
        public string ToFile(string path, int? line = null, string? anchor = null)
        {
            string address = navigation.GetUriWithQueryParameters(navigation.Uri.Split('#')[0], new Dictionary<string, object?> { ["path"] = null, ["file"] = path, ["at"] = line });
            return string.IsNullOrEmpty(anchor) ? address : $"{address}#{Uri.EscapeDataString(anchor)}";
        }
    }
}
