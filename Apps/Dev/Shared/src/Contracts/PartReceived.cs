namespace Markwardt.Portal.Dev.Shared;

/// <summary>How much of a file sent in parts has arrived.</summary>
public sealed record PartReceived
{
    /// <summary>Gets the size in bytes, which the next part starts at.</summary>
    public required long Received { get; init; }
}
