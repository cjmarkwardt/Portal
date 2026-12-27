namespace Markwardt.Portal.Api;

/// <summary>
/// The installed modules and what can be added.
/// </summary>
public sealed record ModulesView
{
    /// <summary>Gets the installed modules.</summary>
    public required IReadOnlyList<ModuleRow> Modules { get; init; }

    /// <summary>Gets the modules that come with the portal and are not installed.</summary>
    public required IReadOnlyList<BundledRow> Available { get; init; }

    /// <summary>Gets why those could not be listed.</summary>
    public string? AvailableError { get; init; }

    /// <summary>Gets the updates that wait for a restart.</summary>
    public required IReadOnlyList<WaitingUpdate> Waiting { get; init; }
}
