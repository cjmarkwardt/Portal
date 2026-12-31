namespace Markwardt.Portal.Modules;

/// <inheritdoc />
/// <param name="time">The clock.</param>
internal sealed class PartUploads(TimeProvider time) : IPartUploads
{
    private readonly int mostUnfinished = 50;
    private readonly TimeSpan abandoned = TimeSpan.FromDays(1);
    private readonly TimeSpan remembered = TimeSpan.FromHours(1);
    private readonly Lock starting = new();
    private readonly ConcurrentDictionary<string, Unfinished> unfinished = new();

    // A sender that did not hear the answer to its last part gets it again, rather than sending the file over.
    private readonly ConcurrentDictionary<string, Finished> finished = new();

    /// <inheritdoc />
    public async Task<PartTaken<T>> Take<T>(PartUpload part, Stream content, long? length, Func<Stream, CancellationToken, Task<T>> complete, CancellationToken cancellation = default)
        where T : class
    {
        long size = length ?? throw new PartException("The size of the part is not given.", StatusCodes.Status411LengthRequired);
        if (part.Id.Length != 32 || !part.Id.All(char.IsAsciiHexDigit) || part.Size <= 0 || part.Offset < 0
            || size < 0 || size > PartUpload.LargestPart || part.Offset > part.Size - size)
        {
            throw new PartException("The request is not understood.", StatusCodes.Status400BadRequest);
        }

        // The name says whose it is and how large it will be, so that one kept from before a restart is taken up again.
        string owner = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(part.Owner)).AsSpan(0, 16));
        string path = Path.Combine(Path.GetFullPath(part.Folder), $"{owner}-{part.Id}-{part.Size}.part");
        Forget();
        Unfinished upload = Start(path, part);
        await upload.Gate.WaitAsync(cancellation);
        try
        {
            if (finished.TryGetValue(path, out Finished? done) && done.Answer is T known)
            {
                unfinished.TryRemove(path, out _);
                await content.CopyToAsync(Stream.Null, cancellation);
                return new() { Answer = known };
            }

            long received = File.Exists(path) ? new FileInfo(path).Length : 0;
            if (part.Offset != received)
            {
                await content.CopyToAsync(Stream.Null, cancellation);
                return new() { Received = received };
            }

            await Append(path, content, received, size, cancellation);
            upload.Heard = time.GetUtcNow();

            // The file's own time is what it is dropped by after a restart.
            File.SetLastWriteTimeUtc(path, upload.Heard.UtcDateTime);
            if (received + size < part.Size)
            {
                return new() { Received = received + size };
            }

            T answer;
            try
            {
                await using FileStream whole = File.OpenRead(path);
                answer = await complete(whole, cancellation);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                Drop(path);
                throw;
            }

            finished[path] = new(answer, time.GetUtcNow());
            Drop(path);
            return new() { Answer = answer };
        }
        finally
        {
            upload.Gate.Release();
        }
    }

    private Unfinished Start(string path, PartUpload part)
    {
        lock (starting)
        {
            if (unfinished.TryGetValue(path, out Unfinished? known))
            {
                return known;
            }

            string[] holders = [part.Owner, .. part.Also];
            if (!File.Exists(path) && !finished.ContainsKey(path))
            {
                Sweep(Path.GetDirectoryName(path)!);
                Unfinished[] theirs = [.. unfinished.Values.Where(other => other.Holders.Intersect(holders).Any())];
                if (theirs.Length >= mostUnfinished)
                {
                    throw new PartException("Too many uploads are unfinished. Try again later.", StatusCodes.Status429TooManyRequests);
                }

                if (part.Size > part.Allowance - theirs.Sum(other => other.Size))
                {
                    throw new PartException("The limit of what you may send for now is reached. Try again later.", StatusCodes.Status400BadRequest);
                }
            }

            Unfinished started = new() { Holders = holders, Size = part.Size, Heard = time.GetUtcNow() };
            unfinished[path] = started;
            return started;
        }
    }

    private async Task Append(string path, Stream content, long start, long size, CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        FileStreamOptions options = new() { Mode = FileMode.OpenOrCreate, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        await using FileStream target = new(path, options);
        target.Position = start;
        try
        {
            byte[] buffer = new byte[81920];
            long written = 0;
            int read;
            while ((read = await content.ReadAsync(buffer, cancellation)) > 0 && (written += read) <= size)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellation);
            }

            if (written != size)
            {
                throw new PartException("The part did not arrive whole.", StatusCodes.Status400BadRequest);
            }
        }
        catch
        {
            // Only whole parts are kept.
            target.SetLength(start);
            throw;
        }
    }

    private void Drop(string path)
    {
        unfinished.TryRemove(path, out _);
        File.Delete(path);
    }

    private void Forget()
    {
        DateTimeOffset now = time.GetUtcNow();
        foreach ((string path, Finished done) in finished)
        {
            if (now - done.At > remembered)
            {
                finished.TryRemove(path, out _);
            }
        }

        foreach ((string path, Unfinished upload) in unfinished)
        {
            if (now - upload.Heard > abandoned && upload.Gate.CurrentCount > 0)
            {
                unfinished.TryRemove(path, out _);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }
    }

    // Those left from before a restart are known to nothing here, so they are dropped by their age.
    private void Sweep(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (string path in Directory.EnumerateFiles(folder, "*.part"))
        {
            if (!unfinished.ContainsKey(path) && File.GetLastWriteTimeUtc(path) < (time.GetUtcNow() - abandoned).UtcDateTime)
            {
                File.Delete(path);
            }
        }
    }

    private sealed record Finished(object Answer, DateTimeOffset At);

    private sealed record Unfinished
    {
        public required IReadOnlyList<string> Holders { get; init; }

        public required long Size { get; init; }

        public required DateTimeOffset Heard { get; set; }

        public SemaphoreSlim Gate { get; } = new(1, 1);
    }
}
