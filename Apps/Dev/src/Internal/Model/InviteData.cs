namespace Markwardt.Portal.Dev;

/// <summary>An invite link of a suite.</summary>
internal sealed record InviteData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The role those joining get.</summary>
    public Role Role { get; set; }

    /// <summary>The role from before roles were fixed, only read to carry it over.</summary>
    public string RoleId { get; set; } = "";

    /// <summary>Who made it.</summary>
    public string MakerId { get; set; } = "";

    /// <summary>Users already added.</summary>
    public HashSet<string> Joined { get; set; } = [];
}
