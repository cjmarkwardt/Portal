namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Switches a change between Plan and Act, which starts no work by itself.
/// </summary>
public sealed record SetMode : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The mode.</summary>
    public required ChangeMode Mode { get; init; }
}
