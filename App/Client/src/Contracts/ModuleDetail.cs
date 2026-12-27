namespace Markwardt.Portal.Api;

/// <summary>
/// Everything about an installed module.
/// </summary>
public sealed record ModuleDetail
{
    /// <summary>Gets the module.</summary>
    public required ModuleRow Module { get; init; }

    /// <summary>Gets the description.</summary>
    public required string Description { get; init; }

    /// <summary>Gets the version of the module library.</summary>
    public string? Library { get; init; }

    /// <summary>Gets a value indicating whether it comes with the portal.</summary>
    public bool IsBundled { get; init; }

    /// <summary>Gets a value indicating whether it is meant to run.</summary>
    public bool IsEnabled { get; init; }

    /// <summary>Gets where releases come from.</summary>
    public required string Source { get; init; }

    /// <summary>Gets the address of the source.</summary>
    public string? SourceUrl { get; init; }

    /// <summary>Gets a value indicating whether the source is a release address.</summary>
    public bool IsApi { get; init; }

    /// <summary>Gets a value indicating whether a token is saved for it.</summary>
    public bool HasToken { get; init; }

    /// <summary>Gets the subdomain.</summary>
    public required string Subdomain { get; init; }

    /// <summary>Gets the sender name.</summary>
    public string? SenderName { get; init; }

    /// <summary>Gets the sender address.</summary>
    public string? SenderAddress { get; init; }

    /// <summary>Gets the settings.</summary>
    public required IReadOnlyList<SettingView> Settings { get; init; }

    /// <summary>Gets the permissions.</summary>
    public required IReadOnlyList<PermissionView> Permissions { get; init; }

    /// <summary>Gets the end of the log.</summary>
    public required string Log { get; init; }

    /// <summary>Gets the updates that wait for a restart.</summary>
    public required IReadOnlyList<WaitingUpdate> Waiting { get; init; }
}
