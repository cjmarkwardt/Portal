namespace Markwardt.Portal.Api;

/// <summary>
/// The modules of the portal.
/// </summary>
public sealed record ModulesView
{
    /// <summary>Gets the modules.</summary>
    public required IReadOnlyList<ModuleRow> Modules { get; init; }
}
