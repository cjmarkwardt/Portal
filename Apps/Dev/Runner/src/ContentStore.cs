namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// The files release scripts handed back lately, by checksum, so that the Deploy of a release made here fetches none
/// of them back.
/// </summary>
internal interface IContentStore
{
    /// <summary>Puts a content in place, fetching it from Dev when it is not here.</summary>
    /// <param name="client">Talks to Dev.</param>
    /// <param name="jobId">The job it is for.</param>
    /// <param name="sha256">The checksum.</param>
    /// <param name="target">The file to make, which nothing is to write to.</param>
    /// <param name="cancellation">Cancels the fetch.</param>
    /// <returns>A task that completes once it is there.</returns>
    Task Place(IDevClient client, string jobId, string sha256, string target, CancellationToken cancellation = default);

    /// <summary>Keeps a file, which is moved here.</summary>
    /// <param name="sha256">The checksum of its content.</param>
    /// <param name="file">The file.</param>
    void Keep(string sha256, string file);

    /// <summary>Removes what was not used for long.</summary>
    void Tidy();
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
internal sealed class ContentStore(RunnerPaths paths) : IContentStore
{
    private readonly TimeSpan kept = TimeSpan.FromDays(14);

    /// <inheritdoc />
    public async Task Place(IDevClient client, string jobId, string sha256, string target, CancellationToken cancellation = default)
    {
        string content = Content(sha256);
        if (!File.Exists(content))
        {
            string arriving = $"{content}.{Guid.NewGuid():N}.part";
            try
            {
                await client.Download(jobId, sha256, arriving, cancellation);
                string arrived;
                await using (FileStream stream = File.OpenRead(arriving))
                {
                    arrived = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellation));
                }

                if (arrived != sha256)
                {
                    throw new InvalidDataException("A release file arrived damaged.");
                }

                File.Move(arriving, content, true);
            }
            finally
            {
                File.Delete(arriving);
            }
        }

        File.SetLastWriteTimeUtc(content, DateTime.UtcNow);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (OperatingSystem.IsWindows() || Link(content, target) != 0)
        {
            File.Copy(content, target, true);
        }
    }

    /// <inheritdoc />
    public void Keep(string sha256, string file)
    {
        Directory.CreateDirectory(paths.Contents);
        File.Move(file, Content(sha256), true);
        File.SetLastWriteTimeUtc(Content(sha256), DateTime.UtcNow);
    }

    /// <inheritdoc />
    public void Tidy()
    {
        foreach (string file in Directory.Exists(paths.Contents) ? Directory.GetFiles(paths.Contents) : [])
        {
            if (File.GetLastWriteTimeUtc(file) < DateTime.UtcNow - kept)
            {
                File.Delete(file);
            }
        }
    }

    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    private static extern int Link(string existing, string target);

    private string Content(string sha256)
        => sha256.Length == 64 && sha256.All(char.IsAsciiHexDigitLower) ? Path.Combine(paths.Contents, sha256) : throw new InvalidDataException("A checksum is not one.");
}
