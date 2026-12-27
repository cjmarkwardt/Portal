namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Restores repositories and large files from such a folder.
/// </summary>
public sealed record RestoreSuiteData : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The folder.</summary>
    public required string Source { get; init; }
}
