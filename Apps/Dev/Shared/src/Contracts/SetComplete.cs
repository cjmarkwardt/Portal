namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Marks complete or incomplete.
/// </summary>
public sealed record SetComplete : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Whether complete.</summary>
    public required bool Complete { get; init; }
}
