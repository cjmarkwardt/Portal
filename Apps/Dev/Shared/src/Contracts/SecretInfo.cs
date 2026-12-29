namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A secret for actions.
/// </summary>
public sealed record SecretInfo
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The environment variable.</summary>
    public required string Name { get; init; }

    /// <summary>The names of the actions that get it.</summary>
    public IReadOnlyList<string> Actions { get; init; } = [];

    /// <summary>Whether its value is to be given again, a backup having left it out.</summary>
    public bool IsMissing { get; init; } = false;
}
