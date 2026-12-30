namespace Markwardt.Portal.Dev.Shared;

/// <summary>An image engine as the Agents page shows it under its runner.</summary>
public sealed record RunnerImageEngine
{
    /// <summary>The image engine.</summary>
    public required ImageEngineInfo Engine { get; init; }

    /// <summary>The names of the person's agents with a level that names it.</summary>
    public IReadOnlyList<string> Agents { get; init; } = [];
}
