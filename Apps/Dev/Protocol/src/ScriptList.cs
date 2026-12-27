namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Scripts.
/// </summary>
public sealed record ScriptList
{
    /// <summary>Their paths.</summary>
    public IReadOnlyList<string> Paths { get; init; } = [];
}
