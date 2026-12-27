namespace Markwardt.Portal.Dev;

/// <summary>A member.</summary>
internal sealed record MemberData
{
    /// <summary>The normal role.</summary>
    public string RoleId { get; set; } = "";

    /// <summary>Side roles.</summary>
    public List<string> SideRoleIds { get; set; } = [];
}
