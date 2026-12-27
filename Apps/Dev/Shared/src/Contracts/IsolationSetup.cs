namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Whether the computer can isolate work.
/// </summary>
public sealed record IsolationSetup
{
    /// <summary>Whether it can be set up at all.</summary>
    public bool IsSupported { get; init; } = false;

    /// <summary>Whether everything is there.</summary>
    public bool IsReady { get; init; } = false;

    /// <summary>The requirements.</summary>
    public IReadOnlyList<SetupCheck> Checks { get; init; } = [];

    /// <summary>What setting up printed.</summary>
    public string? Output { get; init; }

    /// <summary>The command to run once, when sudo needs a password.</summary>
    public string? ManualCommand { get; init; }

    /// <summary>Whether setting up or preparing the virtual machine is under way.</summary>
    public bool IsBusy { get; init; } = false;

    /// <summary>What is under way.</summary>
    public string? Progress { get; init; }
}
