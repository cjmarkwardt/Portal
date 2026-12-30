namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A member of a suite.
/// </summary>
public sealed record Member
{
    /// <summary>The person.</summary>
    public required Person User { get; init; }

    /// <summary>Their email address, for those who manage members.</summary>
    public required string Email { get; init; }

    /// <summary>Their role in the suite.</summary>
    public required Role Role { get; init; }

    /// <summary>Their role set on the product asked about, or null when they have the suite's there.</summary>
    public Role? ProductRole { get; init; }

    /// <summary>The products they have another role on, when the suite is asked about.</summary>
    public IReadOnlyList<MemberOverride> Overrides { get; init; } = [];

    /// <summary>The roles the viewer may give them here, none when the viewer may not change theirs.</summary>
    public IReadOnlyList<Role> Roles { get; init; } = [];

    /// <summary>Whether the viewer may remove them.</summary>
    public bool CanRemove { get; init; } = false;

    /// <summary>Whether the viewer may ban them from the suite.</summary>
    public bool CanBan { get; init; } = false;
}
