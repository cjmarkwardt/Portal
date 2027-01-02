namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Which engines of a registration cannot work, and which have a model server the runner starts.
/// </summary>
internal sealed record EngineReadiness
{
    /// <summary>The identifiers of those without a sign-in, a key or a tool that can be used.</summary>
    public IReadOnlyList<string> Unready { get; init; } = [];

    /// <summary>Those of them whose tool is missing or too old.</summary>
    public IReadOnlyList<string> Outdated { get; init; } = [];

    /// <summary>Those whose model server there is a command to start.</summary>
    public IReadOnlyList<string> Startable { get; init; } = [];
}
