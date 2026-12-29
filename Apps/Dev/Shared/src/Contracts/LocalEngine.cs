namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// One of the viewer's local engines.
/// </summary>
public sealed record LocalEngine
{
    /// <summary>The engine.</summary>
    public required EngineInfo Engine { get; init; }

    /// <summary>The names of the suites it is added to.</summary>
    public IReadOnlyList<string> Suites { get; init; } = [];
}
