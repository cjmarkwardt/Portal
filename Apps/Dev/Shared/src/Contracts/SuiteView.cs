namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite's page.
/// </summary>
public sealed record SuiteView
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>Its address within Dev.</summary>
    public required string Address { get; init; }

    /// <summary>What its address names it by.</summary>
    public required string UrlId { get; init; }

    /// <summary>Whether in use.</summary>
    public required LifeState State { get; init; }

    /// <summary>The products the viewer may see.</summary>
    public IReadOnlyList<ProductSummary> Products { get; init; } = [];

    /// <summary>What the viewer may do in the suite.</summary>
    public IReadOnlyList<string> Can { get; init; } = [];

    /// <summary>Reports with no line yet.</summary>
    public IReadOnlyList<ChangeSummary> Unassigned { get; init; } = [];

    /// <summary>What waits for the viewer.</summary>
    public IReadOnlyList<ChangeSummary> Waiting { get; init; } = [];

    /// <summary>All labels the viewer can see.</summary>
    public IReadOnlyList<Label> Labels { get; init; } = [];

    /// <summary>What is wrong with backups, shown to those who can fix it.</summary>
    public string? BackupWarning { get; init; }

    /// <summary>The viewer's role in the suite, when they have one.</summary>
    public string? RoleName { get; init; }

    /// <summary>Whether the viewer is a member.</summary>
    public bool IsMember { get; init; } = false;

    /// <summary>Whether a portal admin may make themselves an owner.</summary>
    public bool CanTakeOwnership { get; init; } = false;

    /// <summary>Gets the roles the user may take on for a while, highest first.</summary>
    public IReadOnlyList<Role> Assumable { get; init; } = [];
}
