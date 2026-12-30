namespace Markwardt.Portal.Dev.Shared;

/// <summary>An image engine a personal agent's level can name.</summary>
public sealed record ImageChoice
{
    /// <summary>Its identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>The runner it is on.</summary>
    public required string RunnerName { get; init; }

    /// <summary>The model it uses where a level names none, or null for the default.</summary>
    public string? Model { get; init; }

    /// <summary>Whether it is a local server.</summary>
    public bool IsLocal { get; init; } = false;
}
