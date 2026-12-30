namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The actions of a state of a product.
/// </summary>
public sealed record ActionList
{
    /// <summary>Special actions first, then the others as the file orders them.</summary>
    public IReadOnlyList<ActionInfo> Actions { get; init; } = [];

    /// <summary>What is wrong with <c>actions.json</c>, or why it could not be read.</summary>
    public string? Problem { get; init; }

    /// <summary>Whether the viewer may run the custom ones.</summary>
    public bool CanRun { get; init; } = false;
}
