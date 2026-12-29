namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// The desktop session of whoever is signed in to the computer.
/// </summary>
internal interface IDesktop
{
    /// <summary>Gives what a program needs to open a window that the runner itself was started without.</summary>
    /// <param name="cancellation">Cancels the look.</param>
    /// <returns>The variables to add, none when the runner has its own.</returns>
    Task<IReadOnlyDictionary<string, string>> Variables(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="commands">Asks systemd.</param>
/// <param name="own">Gives the runner's own variables.</param>
internal sealed class Desktop(ICommands commands, Func<string, string?> own) : IDesktop
{
    private readonly HashSet<string> needed = ["DISPLAY", "WAYLAND_DISPLAY", "XAUTHORITY", "XDG_SESSION_TYPE", "XDG_CURRENT_DESKTOP", "DBUS_SESSION_BUS_ADDRESS"];

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, string>> Variables(CancellationToken cancellation = default)
    {
        Dictionary<string, string> found = [];

        // Started with the computer, the runner is there before anyone signs in, so only systemd learns of the display.
        if (!OperatingSystem.IsLinux() || !string.IsNullOrEmpty(own("DISPLAY")) || !string.IsNullOrEmpty(own("WAYLAND_DISPLAY")))
        {
            return found;
        }

        (int exit, string printed) = await commands.Run("systemctl", ["--user", "show-environment"], cancellation);
        if (exit != 0)
        {
            return found;
        }

        foreach (string line in printed.Split('\n'))
        {
            string[] parts = line.TrimEnd().Split('=', 2);
            if (parts.Length == 2 && needed.Contains(parts[0]) && string.IsNullOrEmpty(own(parts[0])))
            {
                found[parts[0]] = parts[1];
            }
        }

        return found;
    }
}
