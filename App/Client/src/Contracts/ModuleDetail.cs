namespace Markwardt.Portal.Api;

/// <summary>
/// Everything about a module.
/// </summary>
public sealed record ModuleDetail
{
    /// <summary>Gets the module.</summary>
    public required ModuleRow Module { get; init; }

    /// <summary>Gets the description.</summary>
    public required string Description { get; init; }

    /// <summary>Gets a value indicating whether it is meant to run.</summary>
    public bool IsEnabled { get; init; }

    /// <summary>Gets the subdomain.</summary>
    public required string Subdomain { get; init; }

    /// <summary>Gets the settings.</summary>
    public required IReadOnlyList<SettingView> Settings { get; init; }

    /// <summary>Gets the end of the log.</summary>
    public required string Log { get; init; }
}
