namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// An action.
/// </summary>
public sealed record ActionInfo
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>The script's path in the product.</summary>
    public required string Script { get; init; }

    /// <summary>What it is for.</summary>
    public required ActionKind Kind { get; init; }

    /// <summary>Whether it runs on the server.</summary>
    public required bool IsRemote { get; init; }

    /// <summary>Who may run it, for those who manage actions.</summary>
    public IReadOnlyList<string> RoleIds { get; init; } = [];

    /// <summary>Whether the viewer may run it.</summary>
    public bool CanRun { get; init; } = false;
}
