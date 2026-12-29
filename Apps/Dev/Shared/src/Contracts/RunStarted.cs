namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A run that was started.
/// </summary>
public sealed record RunStarted
{
    /// <summary>The run.</summary>
    public required string Id { get; init; }

    /// <summary>What the runner of the viewer's computer shows to carry a local run out, or null for one on the server.</summary>
    public string? Ticket { get; init; }
}
