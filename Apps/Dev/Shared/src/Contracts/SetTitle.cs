namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Sets a title.
/// </summary>
public sealed record SetTitle : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The title.</summary>
    public required string Title { get; init; }
}
