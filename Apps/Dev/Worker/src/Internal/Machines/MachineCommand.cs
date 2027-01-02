namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A command to run on a machine.
/// </summary>
internal sealed record MachineCommand
{
    /// <summary>The program and its arguments.</summary>
    public required IReadOnlyList<string> Arguments { get; init; }

    /// <summary>The folder to run in.</summary>
    public string? Folder { get; init; }

    /// <summary>Variables, which show in the process list.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();

    /// <summary>Variables that must not show in the process list; a command with them takes no input.</summary>
    public IReadOnlyDictionary<string, string> Secrets { get; init; } = new Dictionary<string, string>();

    /// <summary>What to write to standard input.</summary>
    public Stream? Input { get; init; }

    /// <summary>Where standard output goes, to keep binary content.</summary>
    public Stream? Output { get; init; }

    /// <summary>Is given standard output and standard error as they arrive.</summary>
    public Action<string>? Written { get; init; }

    /// <summary>Whether all it writes to standard output is kept, as a list must be, rather than the end of what is very long.</summary>
    public bool IsWhole { get; init; } = false;

    /// <summary>Whether cancelling must also end it on a machine that would otherwise let it run on; it then takes no secrets.</summary>
    public bool IsStoppable { get; init; } = false;
}
