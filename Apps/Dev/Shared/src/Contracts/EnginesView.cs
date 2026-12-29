namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite's engines.
/// </summary>
public sealed record EnginesView
{
    /// <summary>Remote engines the viewer may see and the viewer's local ones.</summary>
    public IReadOnlyList<EngineInfo> Engines { get; init; } = [];

    /// <summary>The engine the suite uses when none is named.</summary>
    public string? DefaultEngineId { get; init; }

    /// <summary>Whether the viewer may manage remote engines and the default.</summary>
    public bool CanManage { get; init; } = false;

    /// <summary>Whether the viewer may add local engines of theirs.</summary>
    public bool CanAddLocal { get; init; } = false;

    /// <summary>Whether the suite allows local engines.</summary>
    public bool IsLocalOn { get; init; } = true;

    /// <summary>The viewer's local engines that can be added.</summary>
    public IReadOnlyList<LocalChoice> Addable { get; init; } = [];
}
