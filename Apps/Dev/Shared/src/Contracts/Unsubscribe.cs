namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Turns push off for a browser.
/// </summary>
public sealed record Unsubscribe : IRequest<Done>
{
    /// <summary>The push endpoint.</summary>
    public required string Endpoint { get; init; }
}
