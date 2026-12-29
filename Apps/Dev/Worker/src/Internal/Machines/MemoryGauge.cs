namespace Markwardt.Portal.Dev.Worker;

/// <summary>The memory Dev uses and may use.</summary>
/// <param name="Used">In use, in bytes.</param>
/// <param name="Limit">The limit, in bytes.</param>
internal sealed record MemoryUse(long Used, long Limit);

/// <summary>Measures the memory work takes, so that more waits while there is none for it.</summary>
internal interface IMemoryGauge
{
    /// <summary>Measures it.</summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>What is used and may be.</returns>
    Task<MemoryUse> Read(CancellationToken cancellation = default);
}

/// <summary>
/// Counts what runs in the virtual machine, and the AI's own programs outside it, which are the worker's.
/// </summary>
/// <param name="resources">The limit.</param>
/// <param name="incus">The virtual machine, or nothing without isolation.</param>
internal sealed class MemoryGauge(IResources resources, IIncus? incus) : IMemoryGauge
{
    private readonly long gigabyte = 1024L * 1024 * 1024;

    /// <inheritdoc />
    public async Task<MemoryUse> Read(CancellationToken cancellation = default)
    {
        long used = Programs("/proc", Environment.ProcessId);
        if (incus is not null && await incus.IsRunning(cancellation))
        {
            CommandResult result = await incus.Machine.Run(new MachineCommand { Arguments = ["cat", "/proc/meminfo"] }, cancellation);
            used += result.IsSuccess ? Math.Max(0, Value(result.Output, "MemTotal:") - Value(result.Output, "MemAvailable:")) : 0;
        }

        return new MemoryUse(used, resources.Effective.VmMemoryGb * gigabyte);
    }

    /// <summary>Adds up the memory of every program started by one, and by those.</summary>
    /// <param name="processes">The folder listing the processes.</param>
    /// <param name="ancestor">The one whose descendants count.</param>
    /// <returns>Their resident memory, in bytes.</returns>
    internal long Programs(string processes, int ancestor)
    {
        if (!Directory.Exists(processes))
        {
            return 0;
        }

        Dictionary<int, (int Parent, long Kilobytes)> all = [];
        foreach (string folder in Directory.EnumerateDirectories(processes))
        {
            if (!int.TryParse(Path.GetFileName(folder), CultureInfo.InvariantCulture, out int id))
            {
                continue;
            }

            try
            {
                string status = File.ReadAllText(Path.Combine(folder, "status"));
                all[id] = ((int)Value(status, "PPid:", 1), Value(status, "VmRSS:", 1));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // It ended while being read.
            }
        }

        long total = 0;
        foreach ((int id, (_, long kilobytes)) in all)
        {
            for (int at = id, depth = 0; depth < 64 && all.TryGetValue(at, out (int Parent, long Kilobytes) process); at = process.Parent, depth++)
            {
                if (process.Parent == ancestor)
                {
                    total += kilobytes;
                    break;
                }
            }
        }

        return total * 1024;
    }

    // A line such as "MemAvailable:  123 kB", as bytes unless another unit is asked for.
    private long Value(string text, string name, long unit = 1024)
        => text.Split('\n').FirstOrDefault(line => line.StartsWith(name, StringComparison.Ordinal)) is { } found
            && long.TryParse(found[name.Length..].Trim().Split(' ')[0], CultureInfo.InvariantCulture, out long value)
                ? value * unit
                : 0;
}
