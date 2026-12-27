namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Turns on push for a browser.
/// </summary>
public sealed record Subscribe : IRequest<Done>
{
    /// <summary>The push endpoint.</summary>
    public required string Endpoint { get; init; }

    /// <summary>The browser's key.</summary>
    public required string P256dh { get; init; }

    /// <summary>The browser's secret.</summary>
    public required string Auth { get; init; }
}
