namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The Live AI conversation of a change with one engine.
/// </summary>
internal sealed record StoredSession
{
    /// <summary>The Live AI session.</summary>
    public required string Id { get; init; }

    /// <summary>What it was made with: provider, key and server, as a checksum.</summary>
    public required string Setup { get; init; }

    /// <summary>The folder it works in.</summary>
    public required string Workspace { get; init; }
}
