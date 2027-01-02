namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Which files of a commit are kept by pointer, worked out once for each commit and only from what it altered of one
/// already known, and kept beside the repository.
/// </summary>
internal interface ILfsNames
{
    /// <summary>Gets the files of a commit that are kept by pointer.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="from">A commit much like it, or null for the last one worked out.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>By path, what each points to.</returns>
    Task<IReadOnlyDictionary<string, LfsObject>> Of(SuiteSpace space, string productId, string commit, string? from = null, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
/// <param name="lfs">Git LFS.</param>
internal sealed class LfsNames(IGit git, ILfs lfs) : ILfsNames
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, LfsObject>> Of(SuiteSpace space, string productId, string commit, string? from = null, CancellationToken cancellation = default)
    {
        string directory = space.Repository(productId);
        string folder = $"{directory}/lfs/named";

        if (await Read(space, $"{folder}/{commit.AsId()}", cancellation) is { } known)
        {
            return known;
        }

        string? near = from ?? (await space.Machine.Shell("ls -1t \"$1\" 2>/dev/null | head -n1; true", [folder], cancellation)).Trim();
        Dictionary<string, LfsObject> named = [];

        if (near.Length > 0 && near != commit && await Read(space, $"{folder}/{near.AsId()}", cancellation) is { } other
            && (await git.Try(space, new GitCall { Directory = directory, Arguments = ["cat-file", "-e", $"{near}^{{tree}}"] }, cancellation)).IsSuccess)
        {
            named = other;
            IReadOnlyList<TreeChange> changes = await git.Changes(space, directory, near, commit, cancellation);
            IReadOnlyDictionary<string, LfsObject> found = await lfs.Find(space, directory, [.. changes.Where(change => change.IsFile).Select(change => change.Blob)], cancellation);

            foreach (TreeChange change in changes)
            {
                named.Remove(change.Path);

                if (change.IsFile && found.TryGetValue(change.Blob, out LfsObject? pointed))
                {
                    named[change.Path] = pointed;
                }
            }
        }
        else
        {
            named = new(await lfs.List(space, directory, commit, cancellation));
        }

        await using MemoryStream record = new(JsonSerializer.SerializeToUtf8Bytes(named, DevJson.Options));
        await space.Machine.Must(new MachineCommand { Arguments = ["sh", "-c", "mkdir -p \"$1\" && cat > \"$1/.$2.$$\" && mv \"$1/.$2.$$\" \"$1/$2\"", "sh", folder, commit], Input = record }, cancellation);
        return named;
    }

    private async Task<Dictionary<string, LfsObject>?> Read(SuiteSpace space, string file, CancellationToken cancellation)
    {
        CommandResult kept = await space.Machine.Run(new MachineCommand { Arguments = ["sh", "-c", "cat \"$1\" 2>/dev/null && touch \"$1\"", "sh", file], IsWhole = true }, cancellation);

        try
        {
            return kept.IsSuccess ? JsonSerializer.Deserialize<Dictionary<string, LfsObject>>(kept.Output, DevJson.Options) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
