namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A suite kept as plain folders on this computer, under <c>data</c> in its own folder.
/// </summary>
internal interface ISuiteDisk
{
    /// <summary>Gets where a suite's files are, without making anything.</summary>
    /// <param name="suite">The suite.</param>
    /// <returns>Where they are.</returns>
    SuiteSpace Space(SuiteRef suite);

    /// <summary>Deletes everything the worker keeps of a suite.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is gone.</returns>
    Task Delete(SuiteRef suite, CancellationToken cancellation = default);

    /// <summary>Gets the disk a suite's files take.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The bytes.</returns>
    Task<long> Used(SuiteRef suite, CancellationToken cancellation = default);

    /// <summary>Gets what a suite uses of the computer, its disk as measured in the last minutes or else now.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The use, without the counts of work.</returns>
    Task<ResourceUse> Measure(SuiteRef suite, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="host">This computer.</param>
/// <param name="time">The clock.</param>
internal sealed class SuiteDisk(IMachine host, TimeProvider time) : ISuiteDisk
{
    private readonly TimeSpan measuredEvery = TimeSpan.FromMinutes(10);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> gates = new();
    private readonly SemaphoreSlim measuring = new(1, 1);
    private readonly Dictionary<string, (DateTimeOffset Time, long Used, IReadOnlyList<DiskPart> Parts)> measured = [];

    /// <inheritdoc />
    public SuiteSpace Space(SuiteRef suite)
        => new() { Suite = suite, Machine = host, Root = Root(suite), Gate = gates.GetOrAdd(suite.Key, _ => new SemaphoreSlim(1, 1)) };

    /// <inheritdoc />
    public Task Delete(SuiteRef suite, CancellationToken cancellation = default)
        => host.Shell("chmod -R u+w \"$1\" 2>/dev/null; rm -rf \"$1\"", [Root(suite)], cancellation);

    /// <inheritdoc />
    public async Task<long> Used(SuiteRef suite, CancellationToken cancellation = default)
    {
        CommandResult disk = await host.Run(new MachineCommand { Arguments = ["du", "-s", "-B1", Root(suite)] }, cancellation);
        return long.TryParse(disk.Output.Split('\t')[0], CultureInfo.InvariantCulture, out long bytes) ? bytes : 0;
    }

    /// <inheritdoc />
    public async Task<ResourceUse> Measure(SuiteRef suite, CancellationToken cancellation = default)
    {
        using Process process = Process.GetCurrentProcess();
        TimeSpan before = process.TotalProcessorTime;
        long started = Stopwatch.GetTimestamp();
        await Task.Delay(200, cancellation);
        process.Refresh();
        double percent = (process.TotalProcessorTime - before) / Stopwatch.GetElapsedTime(started) / Environment.ProcessorCount * 100;
        (long used, IReadOnlyList<DiskPart> parts) = await Disk(suite, cancellation);
        return new ResourceUse
        {
            MemoryBytes = process.WorkingSet64,
            MemoryCapacity = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes,
            CpuPercent = Math.Round(percent, 1),
            Cpus = Environment.ProcessorCount,
            DiskBytes = used,
            DiskParts = parts,
            DiskCapacity = Directory.Exists(suite.Location) ? new DriveInfo(suite.Location).TotalSize : 0
        };
    }

    // Counting reads every folder there is, so it is done only now and then, once for all who ask.
    private async Task<(long Used, IReadOnlyList<DiskPart> Parts)> Disk(SuiteRef suite, CancellationToken cancellation = default)
    {
        string data = Root(suite);
        await measuring.WaitAsync(cancellation);
        try
        {
            foreach (string old in measured.Where(item => item.Value.Time <= time.GetUtcNow() - measuredEvery).Select(item => item.Key).ToList())
            {
                measured.Remove(old);
            }

            if (measured.TryGetValue(data, out (DateTimeOffset Time, long Used, IReadOnlyList<DiskPart> Parts) known))
            {
                return (known.Used, known.Parts);
            }

            long used = await Used(suite, cancellation);
            IReadOnlyList<DiskPart> parts = await Parts(data, cancellation);
            measured[data] = (time.GetUtcNow(), used, parts);
            return (used, parts);
        }
        finally
        {
            measuring.Release();
        }
    }

    private async Task<IReadOnlyList<DiskPart>> Parts(string data, CancellationToken cancellation = default)
    {
        List<DiskPart> parts = [];

        foreach ((string name, string[] folders) in new (string, string[])[] { ("Repositories And Large Files", ["repos"]), ("Copies", ["copies", "gits", "lines", "outgoing"]), ("Caches", ["shared", "build", "index", "updates"]) })
        {
            // Only the folders that are there, so that du does not count the whole suite for one that is not.
            CommandResult sizes = await host.Run(new MachineCommand { Arguments = ["sh", "-c", "cd \"$1\" 2>/dev/null || exit 0; shift; for folder; do shift; [ -e \"$folder\" ] && set -- \"$@\" \"$folder\"; done; [ $# -eq 0 ] || du -s -c -B1 -- \"$@\" 2>/dev/null | tail -n1", "sh", data, .. folders] }, cancellation);
            long size = long.TryParse(sizes.Output.Split('\t')[0], CultureInfo.InvariantCulture, out long found) ? found : 0;

            if (size > 0 || name != "Copies")
            {
                parts.Add(new DiskPart { Name = name, Bytes = size });
            }
        }

        return parts;
    }

    private string Root(SuiteRef suite)
        => Path.Combine(Path.GetFullPath(suite.Location), "data");
}
