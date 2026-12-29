namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A member whose role changes.
/// </summary>
public sealed record RoleChange
{
    /// <summary>The member.</summary>
    public required Person User { get; init; }

    /// <summary>Their role in the suite now.</summary>
    public required Role From { get; init; }

    /// <summary>Their role then, which is the one they have on the product.</summary>
    public required Role To { get; init; }
}
