namespace Markwardt.Portal.Dev.Shared;

/// <summary>The lower role the user has taken on, which every page says.</summary>
public sealed record AssumedRole
{
    /// <summary>Gets the suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>Gets the suite's name.</summary>
    public required string SuiteName { get; init; }

    /// <summary>Gets the role taken on.</summary>
    public required Role Role { get; init; }

    /// <summary>Gets the roles that can be taken on instead, highest first.</summary>
    public IReadOnlyList<Role> Lower { get; init; } = [];
}
