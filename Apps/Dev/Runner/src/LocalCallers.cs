namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Says whether a connection from this computer comes from the runner's own user: any program on the computer can
/// reach a loopback port, another user's included.
/// </summary>
internal interface ILocalCallers
{
    /// <summary>Whether the other end of a loopback connection is the runner's user.</summary>
    /// <param name="callerPort">The port it connects from.</param>
    /// <param name="ownPort">The port it connects to.</param>
    /// <returns>Whether it is; false where that cannot be told.</returns>
    bool IsOwner(int callerPort, int ownPort);
}

/// <inheritdoc />
internal sealed class LocalCallers : ILocalCallers
{
    /// <inheritdoc />
    public bool IsOwner(int callerPort, int ownPort)
    {
        if (OperatingSystem.IsWindows())
        {
            return IsInSession(callerPort, ownPort);
        }

        string? own = File.ReadLines("/proc/self/status").FirstOrDefault(line => line.StartsWith("Uid:", StringComparison.Ordinal))?.Split('\t', StringSplitOptions.RemoveEmptyEntries) is { Length: > 2 } ids ? ids[2] : null;
        return own is not null && Owner(["/proc/net/tcp", "/proc/net/tcp6"], callerPort, ownPort) == own;
    }

    /// <summary>Finds the user of a loopback connection in the kernel's table.</summary>
    /// <param name="tables">The tables to look through.</param>
    /// <param name="callerPort">The port it connects from.</param>
    /// <param name="ownPort">The port it connects to.</param>
    /// <returns>The user's number, or nothing where it is not listed.</returns>
    internal string? Owner(IEnumerable<string> tables, int callerPort, int ownPort)
    {
        // 127.0.0.1 as the kernel writes it, alone or at the end of an address mapped into IPv6.
        string loopback = "0100007F";
        string from = $"{loopback}:{callerPort:X4}";
        string to = $"{loopback}:{ownPort:X4}";
        foreach (string table in tables.Where(File.Exists))
        {
            foreach (string line in File.ReadLines(table))
            {
                string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length > 7 && fields[1].EndsWith(from, StringComparison.Ordinal) && fields[2].EndsWith(to, StringComparison.Ordinal))
                {
                    return fields[7];
                }
            }
        }

        return null;
    }

    // Windows has no user in its table but the process, whose session is the signed-in user's.
    [SupportedOSPlatform("windows")]
    private bool IsInSession(int callerPort, int ownPort)
    {
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, 2, 4, 0);
        IntPtr table = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedTcpTable(table, ref size, false, 2, 4, 0) != 0)
            {
                return false;
            }

            // A count, then rows of six numbers: state, local address, local port, remote address, remote port, process.
            int count = Marshal.ReadInt32(table);
            for (int row = 0; row < count; row++)
            {
                int start = 4 + (row * 24);
                if (Port(Marshal.ReadInt32(table, start + 8)) == callerPort && Port(Marshal.ReadInt32(table, start + 16)) == ownPort)
                {
                    using Process caller = Process.GetProcessById(Marshal.ReadInt32(table, start + 20));
                    using Process own = Process.GetCurrentProcess();
                    return caller.SessionId == own.SessionId;
                }
            }

            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(table);
        }
    }

    // The table holds ports in network order.
    private int Port(int value)
        => ((value & 0xFF) << 8) | ((value >> 8) & 0xFF);

    [SupportedOSPlatform("windows")]
    [DllImport("iphlpapi.dll")]
    private static extern int GetExtendedTcpTable(IntPtr table, ref int size, bool sorted, int family, int tableClass, int reserved);
}
