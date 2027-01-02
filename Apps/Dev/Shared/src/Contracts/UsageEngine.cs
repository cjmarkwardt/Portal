namespace Markwardt.Portal.Dev.Shared;

/// <summary>The usage of one engine behind an agent, which names no engine.</summary>
public sealed record UsageEngine
{
    /// <summary>Each window, its percentage being against the limit that holds for the viewer.</summary>
    public IReadOnlyList<UsageWindow> Windows { get; init; } = [];

    /// <summary>Whether it has no limit, as a local model.</summary>
    public bool IsUnlimited { get; init; } = false;

    /// <summary>Whether it is the one in use.</summary>
    public bool IsInUse { get; init; } = false;

    /// <summary>Whether work could start on it now.</summary>
    public bool IsAvailable { get; init; } = false;
}
