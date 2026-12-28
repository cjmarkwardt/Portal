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

    /// <summary>Whether the viewer may add local engines.</summary>
    public bool CanAddLocal { get; init; } = false;

    /// <summary>The viewer's computers that can run local engines.</summary>
    public IReadOnlyList<Computer> Computers { get; init; } = [];

    /// <summary>How to sign in a subscription on the server.</summary>
    public IReadOnlyList<string> SignInHelp { get; init; } = [];
}
