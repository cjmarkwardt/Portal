namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Makes a script an action, or changes one.
/// </summary>
public sealed record SaveAction : IRequest<IdResult>
{
    /// <summary>The action; an empty identifier adds one.</summary>
    public required ActionInfo Action { get; init; }
}
