namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A code that signs a runner in.
/// </summary>
public sealed record PairingCode
{
    /// <summary>The code, good for ten minutes.</summary>
    public required string Code { get; init; }

    /// <summary>The command to run.</summary>
    public required string Command { get; init; }

    /// <summary>Gets what to run in PowerShell on a Windows computer.</summary>
    public required string WindowsCommand { get; init; }
}
