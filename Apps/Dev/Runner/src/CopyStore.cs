namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// The local copies of products: one for each line used and each unmerged change, fetching only contents it lacks.
/// </summary>
internal interface ICopyStore
{
    /// <summary>
    /// Makes a copy hold a job's files, waiting while something runs from it. Files a run made stay.
    /// </summary>
    /// <param name="client">Fetches contents, signed in as whoever the job is for.</param>
    /// <param name="job">The job.</param>
    /// <param name="manifest">What the copy is to hold.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>The copy, which is another's to use once disposed.</returns>
    Task<ICopy> Prepare(IDevClient client, RunnerJob job, SourceManifest manifest, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
internal sealed class CopyStore(RunnerPaths paths) : ICopyStore
{
    private readonly long largestCache = 4L * 1024 * 1024 * 1024;

    private readonly ConcurrentDictionary<string, SemaphoreSlim> locks = new();

    /// <inheritdoc />
    public async Task<ICopy> Prepare(IDevClient client, RunnerJob job, SourceManifest manifest, CancellationToken cancellation = default)
    {
        string name = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(job.CopyKey)))[..20];
        SemaphoreSlim gate = locks.GetOrAdd(name, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellation);
        try
        {
            string folder = Path.Combine(paths.Copies, name);
            string files = Path.Combine(folder, "files");
            string record = Path.Combine(folder, "manifest.json");
            Directory.CreateDirectory(files);
            foreach (string product in job.Folders)
            {
                Directory.CreateDirectory(paths.Within(files, product));
            }

            HashSet<string> wanted = [.. manifest.Files.Select(file => $"{file.Product}/{file.Path}")];
            if (File.Exists(record))
            {
                SourceManifest previous = JsonSerializer.Deserialize<SourceManifest>(await File.ReadAllTextAsync(record, cancellation), DevJson.Options)!;
                foreach (SourceFile gone in previous.Files.Where(file => !wanted.Contains($"{file.Product}/{file.Path}")))
                {
                    File.Delete(paths.Within(files, $"{gone.Product}/{gone.Path}"));
                }
            }

            foreach (SourceFile file in manifest.Files)
            {
                await Place(client, job.Id, file, paths.Within(files, $"{file.Product}/{file.Path}"), cancellation);
            }

            await File.WriteAllTextAsync(record, JsonSerializer.Serialize(manifest, DevJson.Options), cancellation);
            Trim();
            return new Copy(files, gate);
        }
        catch
        {
            gate.Release();
            throw;
        }
    }

    private async Task Place(IDevClient client, string jobId, SourceFile file, string target, CancellationToken cancellation)
    {
        if (!File.Exists(target) || new FileInfo(target).Length != file.Size || await Hash(target, cancellation) != file.Sha256)
        {
            if (file.Sha256.Length != 64 || !file.Sha256.All(char.IsAsciiHexDigitLower))
            {
                throw new InvalidDataException("A checksum is not one.");
            }

            string blob = Path.Combine(paths.Blobs, file.Sha256);
            if (!File.Exists(blob))
            {
                string partial = $"{blob}.part";
                await client.Download(jobId, file.Sha256, partial, cancellation);
                if (await Hash(partial, cancellation) != file.Sha256)
                {
                    File.Delete(partial);
                    throw new InvalidDataException($"{file.Path} arrived damaged.");
                }

                File.Move(partial, blob, true);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(blob, target, true);
        }

        if (file.IsExecutable && !OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(target, File.GetUnixFileMode(target) | UnixFileMode.UserExecute);
        }
    }

    private async Task<string> Hash(string file, CancellationToken cancellation)
    {
        await using FileStream stream = File.OpenRead(file);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellation));
    }

    // Only what can be fetched again is removed, the longest unused first.
    private void Trim()
    {
        if (!Directory.Exists(paths.Blobs))
        {
            return;
        }

        long total = 0;
        foreach (FileInfo blob in new DirectoryInfo(paths.Blobs).GetFiles().OrderByDescending(file => file.LastAccessTimeUtc))
        {
            total += blob.Length;
            if (total > largestCache)
            {
                blob.Delete();
            }
        }
    }
}
