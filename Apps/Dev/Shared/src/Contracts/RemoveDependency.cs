namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Has a change no longer depend on another.
/// </summary>
public sealed record RemoveDependency : IRequest<Done>
{
    /// <summary>The change that waits.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The change depended on.</summary>
    public required string OnChangeId { get; init; }
}
