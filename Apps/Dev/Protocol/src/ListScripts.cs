namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Single-file C# scripts that could be actions.
/// </summary>
public sealed record ListScripts : IRequest<ScriptList>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The state.</summary>
    public required TreeRef Tree { get; init; }
}
