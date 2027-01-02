namespace Markwardt.Portal.Dev.Shared;

/// <summary>Reads the services linked to the account one of the viewer's engines is logged in with.</summary>
public sealed record ListEngineConnectors : IRequest<ConnectorList>
{
    /// <summary>The engine.</summary>
    public required string EngineId { get; init; }
}
