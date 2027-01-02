namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The files a change altered.
/// </summary>
public sealed record GetChangedFiles : IRequest<ChangedFiles>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The version already shown, which is only said to be the same where it is.</summary>
    public string? Known { get; init; }
}
