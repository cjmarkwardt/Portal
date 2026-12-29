namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Adds a local engine of the viewer to a suite, or says anew who can put a change on it there.
/// </summary>
public sealed record AddLocalEngine : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The engine.</summary>
    public required string EngineId { get; init; }

    /// <summary>Whether any developer can put a change on it, rather than only its person.</summary>
    public bool IsShared { get; init; } = false;
}
