namespace Markwardt.Portal.Dev.Shared;

/// <summary>The services linked to an engine's account.</summary>
public sealed record ConnectorList
{
    /// <summary>The services.</summary>
    public IReadOnlyList<EngineConnector> Connectors { get; init; } = [];

    /// <summary>Why they could not be read, or null.</summary>
    public string? Problem { get; init; }
}
