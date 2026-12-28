namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// An action a product's <c>actions.json</c> defines.
/// </summary>
public sealed record ActionInfo
{
    /// <summary>The name, which is the kind's for a special action.</summary>
    public required string Name { get; init; }

    /// <summary>The script's path in the product.</summary>
    public required string Script { get; init; }

    /// <summary>What it is for. Only custom ones are run by hand.</summary>
    public required ActionKind Kind { get; init; }

    /// <summary>Whether it runs on the server.</summary>
    public required bool IsRemote { get; init; }
}
