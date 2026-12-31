namespace Markwardt.Portal.Dev.Worker;

/// <summary>Measures what of the computer work uses now, as far as it counts against the limits.</summary>
internal interface IUseMeter
{
    /// <summary>Measures it, which takes a moment since processor use is told by what is used over time.</summary>
    /// <param name="suites">The suites whose disks are measured.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>What is in use.</returns>
    Task<LocalUse> Read(IReadOnlyList<SuiteRef> suites, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="memory">Measures the memory.</param>
/// <param name="sandbox">Measures the suites' disks.</param>
/// <param name="incus">The virtual machine, or nothing without isolation.</param>
internal sealed class UseMeter(IMemoryGauge memory, ISandbox sandbox, IIncus? incus) : IUseMeter
{
    private readonly TimeSpan sample = TimeSpan.FromMilliseconds(500);

    // The unit /proc counts processor time in, which Linux keeps at a hundredth of a second.
    private readonly double ticksPerSecond = 100;

    /// <inheritdoc />
    public async Task<LocalUse> Read(IReadOnlyList<SuiteRef> suites, CancellationToken cancellation = default)
    {
        Dictionary<int, long> before = Times("/proc", Environment.ProcessId);
        long? machineBefore = await Machine(cancellation);
        long started = Stopwatch.GetTimestamp();
        await Task.Delay(sample, cancellation);
        long? machineAfter = await Machine(cancellation);
        Dictionary<int, long> after = Times("/proc", Environment.ProcessId);
        double seconds = Stopwatch.GetElapsedTime(started).TotalSeconds;

        double programs = after.Sum(process => Math.Max(0, process.Value - before.GetValueOrDefault(process.Key, process.Value))) / ticksPerSecond;
        double machine = machineBefore is { } first && machineAfter is { } second ? Math.Max(0, second - first) / 1_000_000_000d : 0;

        // Each suite once, at its fullest, as a suite that several accounts work on has a disk for each.
        Dictionary<string, long> disks = [];
        foreach (SuiteRef suite in suites)
        {
            long bytes = await sandbox.DiskUsed(suite, cancellation);
            disks[suite.Id] = Math.Max(bytes, disks.GetValueOrDefault(suite.Id));
        }

        return new LocalUse
        {
            Cpus = Math.Round((programs + machine) / seconds, 1),
            MemoryBytes = (await memory.Read(cancellation)).Used,
            Disks = [.. disks.Where(disk => disk.Value > 0).OrderByDescending(disk => disk.Value).Select(disk => new SuiteDiskUse { SuiteId = disk.Key, Bytes = disk.Value })],
        };
    }

    /// <summary>Reads how long each program started by one, and by those, has had a processor.</summary>
    /// <param name="processes">The folder listing the processes.</param>
    /// <param name="ancestor">The one whose descendants count.</param>
    /// <returns>The ticks of each.</returns>
    internal Dictionary<int, long> Times(string processes, int ancestor)
    {
        if (!Directory.Exists(processes))
        {
            return [];
        }

        Dictionary<int, (int Parent, long Ticks)> all = [];
        foreach (string folder in Directory.EnumerateDirectories(processes))
        {
            if (!int.TryParse(Path.GetFileName(folder), CultureInfo.InvariantCulture, out int id))
            {
                continue;
            }

            try
            {
                // The program's name, in parentheses, may itself hold spaces and parentheses; the fields follow the last.
                string stat = File.ReadAllText(Path.Combine(folder, "stat"));
                string[] fields = stat[(stat.LastIndexOf(')') + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length > 12 && int.TryParse(fields[1], CultureInfo.InvariantCulture, out int parent)
                    && long.TryParse(fields[11], CultureInfo.InvariantCulture, out long user) && long.TryParse(fields[12], CultureInfo.InvariantCulture, out long system))
                {
                    all[id] = (parent, user + system);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // It ended while being read.
            }
        }

        Dictionary<int, long> found = [];
        foreach ((int id, (_, long ticks)) in all)
        {
            for (int at = id, depth = 0; depth < 64 && all.TryGetValue(at, out (int Parent, long Ticks) process); at = process.Parent, depth++)
            {
                if (process.Parent == ancestor)
                {
                    found[id] = ticks;
                    break;
                }
            }
        }

        return found;
    }

    // The virtual machine's processor time in nanoseconds, without starting it.
    private async Task<long?> Machine(CancellationToken cancellation = default)
    {
        if (incus is null || !await incus.IsRunning(cancellation) || await incus.Query("/state", cancellation) is not { } json)
        {
            return null;
        }

        using JsonDocument state = JsonDocument.Parse(json);
        return state.RootElement.GetProperty("cpu").GetProperty("usage").GetInt64();
    }
}
