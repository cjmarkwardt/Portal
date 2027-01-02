namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Lists what of a folder is only on the runner's computer, left there by runs of a change.
/// </summary>
public sealed record GetLocalFiles : IRequest<LocalListing>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The folder within the change's product, empty for the product's own.</summary>
    public string Path { get; init; } = string.Empty;
}
