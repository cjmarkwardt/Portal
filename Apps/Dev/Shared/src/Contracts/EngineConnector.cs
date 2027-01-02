namespace Markwardt.Portal.Dev.Shared;

/// <summary>A service linked to an engine's account, such as a mailbox or an issue tracker.</summary>
public sealed record EngineConnector
{
    /// <summary>Its identifier with the provider.</summary>
    public required string Id { get; init; }

    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>Whether the account says it works just now.</summary>
    public bool IsUsable { get; init; } = true;
}
