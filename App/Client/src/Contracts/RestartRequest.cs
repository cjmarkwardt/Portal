namespace Markwardt.Portal.Api;

/// <summary>
/// Restarting the portal.
/// </summary>
public sealed record RestartRequest
{
    /// <summary>Gets a value indicating whether to restart although something does not load.</summary>
    public bool Anyway { get; init; }
}
