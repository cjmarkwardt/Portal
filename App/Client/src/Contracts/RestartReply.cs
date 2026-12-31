namespace Markwardt.Portal.Api;

/// <summary>
/// What came of asking for a restart.
/// </summary>
public sealed record RestartReply
{
    /// <summary>Gets the run that ends, when restarting.</summary>
    public string? Instance { get; init; }
}
