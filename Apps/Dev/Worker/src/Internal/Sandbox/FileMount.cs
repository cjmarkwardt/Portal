namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A folder of the virtual machine mounted on this computer for the AI's file tools. The files are served from inside a
/// container that holds only that folder, so a link the AI makes can lead nowhere else.
/// </summary>
internal interface IFileMount : IAsyncDisposable
{
    /// <summary>Gets the folder on this computer.</summary>
    string Folder { get; }

    /// <summary>Mounts it.</summary>
    /// <param name="server">A process that speaks SFTP on its standard input and output, started here.</param>
    /// <param name="cancellation">Cancels the mount.</param>
    /// <returns>A task that completes once it is mounted.</returns>
    Task Open(ProcessStartInfo server, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="folder">The folder on this computer.</param>
/// <param name="inside">The folder of the container.</param>
/// <param name="host">This computer.</param>
internal sealed class FileMount(string folder, string inside, IMachine host) : IFileMount
{
    private readonly CancellationTokenSource closing = new();

    private Process? client;

    private Process? serving;

    /// <inheritdoc />
    public string Folder => folder;

    /// <inheritdoc />
    public async Task Open(ProcessStartInfo server, CancellationToken cancellation = default)
    {
        await Unmount();
        Directory.CreateDirectory(folder);
        ProcessStartInfo start = new("sshfs") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };

        // Nothing is cached, since the shell changes the same files.
        foreach (string argument in (string[])[$":{inside}", folder, "-f", "-o", "passive,follow_symlinks,dir_cache=no,attr_timeout=0,entry_timeout=0,negative_timeout=0"])
        {
            start.ArgumentList.Add(argument);
        }

        serving = Process.Start(server) ?? throw new WorkerException("The files of the virtual machine could not be served.");
        client = Process.Start(start) ?? throw new WorkerException("sshfs could not be started.");
        _ = Pump(client.StandardOutput.BaseStream, serving.StandardInput.BaseStream);
        _ = Pump(serving.StandardOutput.BaseStream, client.StandardInput.BaseStream);
        Task<string> complaints = serving.StandardError.ReadToEndAsync(closing.Token);
        _ = client.StandardError.ReadToEndAsync(closing.Token);
        long started = Stopwatch.GetTimestamp();

        try
        {
            while (!IsMounted())
            {
                if (client.HasExited || serving.HasExited || Stopwatch.GetElapsedTime(started) > TimeSpan.FromSeconds(60))
                {
                    string said = serving.HasExited ? await complaints : "";
                    await DisposeAsync();
                    throw new WorkerException($"The files of the virtual machine could not be mounted. {said}".Trim());
                }

                await Task.Delay(100, cancellation);
            }
        }
        catch (OperationCanceledException)
        {
            await DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await Unmount();

        foreach (Process? process in (Process?[])[client, serving])
        {
            try
            {
                process?.Kill(true);
            }
            catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
            {
            }

            process?.Dispose();
        }

        client = null;
        serving = null;
        await closing.CancelAsync();
    }

    private bool IsMounted()
        => File.ReadLines("/proc/self/mountinfo").Any(line => line.Split(' ') is { Length: > 4 } parts && parts[4] == folder.Replace(" ", "\\040", StringComparison.Ordinal));

    private async Task Unmount()
    {
        if (IsMounted())
        {
            await host.Run(new MachineCommand { Arguments = ["fusermount3", "-u", "-z", folder] }, CancellationToken.None);
        }
    }

    // Each piece is flushed at once, since the other side waits for it before it sends more.
    private async Task Pump(Stream from, Stream to)
    {
        byte[] buffer = new byte[65536];

        try
        {
            while (await from.ReadAsync(buffer, closing.Token) is > 0 and int count)
            {
                await to.WriteAsync(buffer.AsMemory(0, count), closing.Token);
                await to.FlushAsync(closing.Token);
            }

            to.Close();
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
        {
        }
    }
}
