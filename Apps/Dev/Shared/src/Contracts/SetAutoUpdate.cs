namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Turns auto update on or off, or changes its delay.
/// </summary>
public sealed record SetAutoUpdate : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The delay between checks in minutes, 0 for none, or null to turn it off.</summary>
    public required int? Minutes { get; init; }
}
