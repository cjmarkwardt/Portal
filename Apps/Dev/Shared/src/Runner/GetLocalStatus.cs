namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Asks the runner of this computer how it is.
/// </summary>
public sealed record GetLocalStatus : IRequest<LocalStatus>
{
    /// <summary>The newest version of the runner, which it gets once it is idle.</summary>
    public string Version { get; init; } = string.Empty;
}
