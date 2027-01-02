namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Writes states as zips, straight from the repository: files as they are kept, large ones whole and links as links.
/// </summary>
internal interface ITreeZip
{
    /// <summary>Writes a zip of a commit.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="output">Where it is written as it is made.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>A task that completes once it is whole.</returns>
    /// <exception cref="WorkerException">Git failed.</exception>
    Task Write(SuiteSpace space, string productId, string commit, Stream output, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
/// <param name="lfs">Says where large files are.</param>
/// <param name="host">This computer.</param>
internal sealed class TreeZip(IGit git, ILfs lfs, IMachine host) : ITreeZip
{
    /// <inheritdoc />
    public async Task Write(SuiteSpace space, string productId, string commit, Stream output, CancellationToken cancellation = default)
    {
        string directory = space.Repository(productId);

        // The list of files goes through a file, as it may be long and git does not wait for a slow reader to the end.
        await using FileStream list = new(Path.Combine(Path.GetTempPath(), $"dev-zip-{Guid.NewGuid():N}"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        CommandResult listed = await git.Try(space, new GitCall { Directory = directory, Arguments = ["ls-tree", "-r", "-l", "-z", commit], Output = list }, cancellation);

        if (!listed.IsSuccess)
        {
            throw new WorkerException($"git ls-tree failed: {listed.Tail}");
        }

        list.Position = 0;
        await using HeldStream held = new(output);
        ZipArchive zip = await ZipArchive.CreateAsync(held, ZipArchiveMode.Create, true, null, cancellation);

        Writer writer = new(list, zip, (line, stream, stopping) => Large(space, productId, line, stream, stopping));
        await using BlobStream blobs = new(writer.Begin, writer.Add, writer.End);
        CommandResult read = await git.Pour(space, new GitCall { Directory = directory, Arguments = ["cat-file", "--batch"], InputStream = writer.Wanted }, blobs, cancellation);

        if (!read.IsSuccess || !writer.IsWhole)
        {
            throw new WorkerException($"git cat-file failed: {read.Tail}");
        }

        // Only a whole one is ended, so that one broken off is not taken for it.
        await zip.DisposeAsync();
        await held.FlushAsync(cancellation);
    }

    // Writes the content a pointer stands for, where it is there.
    private async Task<bool> Large(SuiteSpace space, string productId, string pointer, Stream output, CancellationToken cancellation)
    {
        if (lfs.Pointer(pointer) is not { } pointed)
        {
            return false;
        }

        string file = lfs.Location(space, productId, pointed.Id);

        if (ReferenceEquals(space.Machine, host))
        {
            if (!File.Exists(file))
            {
                return false;
            }

            await using FileStream content = new(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await content.CopyToAsync(output, cancellation);
            return true;
        }

        if (!(await space.Machine.Run(new MachineCommand { Arguments = ["test", "-f", file] }, cancellation)).IsSuccess)
        {
            return false;
        }

        await space.Machine.Must(new MachineCommand { Arguments = ["cat", "--", file], Output = output }, cancellation);
        return true;
    }

    /// <summary>Asks git for the files of the list and writes each into the zip as it comes.</summary>
    private sealed class Writer
    {
        // How git marks a symbolic link, whose content is where it leads.
        private readonly string link = "120000";

        private readonly ZipArchive zip;

        private readonly Func<string, Stream, CancellationToken, Task<bool>> large;

        private readonly Channel<TreeLine> asked = Channel.CreateUnbounded<TreeLine>();

        private readonly SemaphoreSlim done = new(0, 1);

        private readonly IAsyncEnumerator<TreeLine> lines;

        private readonly ArrayBufferWriter<byte> small = new();

        private TreeLine? current;

        private Stream? entry;

        private long left;

        private bool isListed;

        public Writer(Stream list, ZipArchive zip, Func<string, Stream, CancellationToken, Task<bool>> large)
        {
            this.zip = zip;
            this.large = large;
            lines = Lines(list).GetAsyncEnumerator();
            Wanted = new LineStream(Next);
        }

        /// <summary>The objects asked for, one a line.</summary>
        public Stream Wanted { get; }

        /// <summary>Whether every file of the list was written.</summary>
        public bool IsWhole => isListed && Interlocked.Read(ref left) == 0;

        public async ValueTask Begin(string id, long? size, CancellationToken cancellation)
        {
            current = await asked.Reader.ReadAsync(cancellation);

            if (size is null || current.Object != id)
            {
                throw new WorkerException($"The file {current.Path} cannot be read.");
            }

            // Only what may be a pointer is looked into before it is written.
            if (current.Mode == link || size is not (> 120 and < 1024))
            {
                entry = await Open(cancellation);
            }
        }

        public async ValueTask Add(ReadOnlyMemory<byte> bytes, CancellationToken cancellation)
        {
            if (entry is null)
            {
                small.Write(bytes.Span);
            }
            else
            {
                await entry.WriteAsync(bytes, cancellation);
            }
        }

        public async ValueTask End(CancellationToken cancellation)
        {
            if (entry is null)
            {
                entry = await Open(cancellation);

                if (!await large(Encoding.UTF8.GetString(small.WrittenSpan), entry, cancellation))
                {
                    await entry.WriteAsync(small.WrittenMemory, cancellation);
                }

                small.ResetWrittenCount();
            }

            await entry.DisposeAsync();
            entry = null;

            if (Interlocked.Decrement(ref left) == 0 && Volatile.Read(ref isListed))
            {
                done.Release();
            }
        }

        private async Task<Stream> Open(CancellationToken cancellation)
        {
            ZipArchiveEntry made = zip.CreateEntry(current!.Path, CompressionLevel.Fastest);
            made.ExternalAttributes = Convert.ToInt32(current.Mode == link ? "120777" : current.Mode, 8) << 16;
            return await made.OpenAsync(cancellation);
        }

        // Git is told that there is no more only once all was written: it may not be waited for long after it ended.
        private async ValueTask<string?> Next(CancellationToken cancellation)
        {
            while (await lines.MoveNextAsync())
            {
                if (lines.Current.IsFile)
                {
                    Interlocked.Increment(ref left);
                    asked.Writer.TryWrite(lines.Current);
                    return lines.Current.Object;
                }
            }

            // Counted as one more, so that whoever takes the last one away says so.
            Interlocked.Increment(ref left);
            Volatile.Write(ref isListed, true);

            if (Interlocked.Decrement(ref left) > 0)
            {
                await done.WaitAsync(cancellation);
            }

            return null;
        }

        private async IAsyncEnumerable<TreeLine> Lines(Stream list)
        {
            byte[] buffer = new byte[81920];
            int held = 0;

            while (await list.ReadAsync(buffer.AsMemory(held)) is > 0 and int count)
            {
                held += count;
                int start = 0;

                while (buffer.AsSpan(start, held - start).IndexOf((byte)0) is >= 0 and int length)
                {
                    yield return TreeLine.Parse(Encoding.UTF8.GetString(buffer, start, length));
                    start += length + 1;
                }

                buffer.AsSpan(start, held - start).CopyTo(buffer);
                held -= start;
            }

            if (held > 0)
            {
                throw new WorkerException("The list of files is broken off.");
            }
        }
    }
}
