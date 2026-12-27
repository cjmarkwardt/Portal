namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What a change altered.
/// </summary>
public sealed record GetChangedFiles : IRequest<ChangedFiles>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
