namespace Markwardt.Portal.Api;

/// <summary>
/// Uninstalling a module.
/// </summary>
public sealed record UninstallRequest
{
    /// <summary>Gets a value indicating whether its data is deleted too.</summary>
    public bool Purge { get; init; }
}
