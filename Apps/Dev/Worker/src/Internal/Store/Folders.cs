namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The folders holding a product's files. On btrfs each is a subvolume, which is copied by a snapshot and removed as one,
/// whatever its size; elsewhere they are plain folders, copied and removed file by file.
/// </summary>
internal interface IFolders
{
    /// <summary>Makes an empty folder, in place of one that is there.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="folder">The folder.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is there.</returns>
    Task Create(SuiteSpace space, string folder, CancellationToken cancellation = default);

    /// <summary>Makes a folder hold what another does, in place of one that is there.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="from">The folder copied.</param>
    /// <param name="to">The new folder.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it does.</returns>
    Task Clone(SuiteSpace space, string from, string to, CancellationToken cancellation = default);

    /// <summary>Removes folders with all they hold, and those beside them that are none of these.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="folders">The folders, or files.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once they are gone.</returns>
    Task Remove(SuiteSpace space, IReadOnlyList<string> folders, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Folders : IFolders
{
    // One of them may itself hold some, as a copy's folder does the product's.
    private readonly string drop = """
        drop() {
          for folder; do
            [ -e "$folder" ] || [ -L "$folder" ] || continue
            if [ -d "$folder" ] && [ ! -L "$folder" ]; then
              btrfs subvolume delete "$folder" >/dev/null 2>&1 && continue
              for inner in "$folder"/* "$folder"/.*; do
                case "${inner##*/}" in .|..) continue ;; esac
                [ -d "$inner" ] && [ ! -L "$inner" ] && btrfs subvolume delete "$inner" >/dev/null 2>&1
              done
              rm -rf "$folder" 2>/dev/null && continue
              chmod -R u+w "$folder" 2>/dev/null
            fi
            rm -rf "$folder" 2>/dev/null || podman unshare rm -rf "$folder"
          done
        }
        """;

    /// <inheritdoc />
    public Task Create(SuiteSpace space, string folder, CancellationToken cancellation = default)
        => space.Machine.Shell($"{drop}\ndrop \"$1\"; mkdir -p \"${{1%/*}}\" && {{ btrfs subvolume create \"$1\" >/dev/null 2>&1 || mkdir -p \"$1\"; }}", [folder], cancellation);

    /// <inheritdoc />
    public Task Clone(SuiteSpace space, string from, string to, CancellationToken cancellation = default)
        => space.Machine.Shell($"{drop}\ndrop \"$2\"; mkdir -p \"${{2%/*}}\" && {{ btrfs subvolume snapshot \"$1\" \"$2\" >/dev/null 2>&1 || {{ drop \"$2\"; cp -a --reflink=auto \"$1\" \"$2\"; }}; }}", [from, to], cancellation);

    /// <inheritdoc />
    public Task Remove(SuiteSpace space, IReadOnlyList<string> folders, CancellationToken cancellation = default)
        => space.Machine.Shell($"{drop}\ndrop \"$@\"", folders, cancellation);
}
