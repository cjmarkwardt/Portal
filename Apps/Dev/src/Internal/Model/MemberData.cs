namespace Markwardt.Portal.Dev;

/// <summary>
/// Someone in a suite.
/// </summary>
internal sealed record MemberData
{
    /// <summary>The role in the suite.</summary>
    public Role Role { get; set; }

    /// <summary>The roles set on products, each replacing the suite's there, by product.</summary>
    public Dictionary<string, Role> ProductRoles { get; set; } = new();

    /// <summary>The role from before roles were fixed, only read to carry it over.</summary>
    public string RoleId { get; set; } = "";
}
