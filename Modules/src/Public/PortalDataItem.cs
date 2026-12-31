namespace Markwardt.Portal.Modules;

/// <summary>
/// One thing of a module's data that can be assigned to a Space of its own, such as a suite.
/// </summary>
public sealed record PortalDataItem
{
    /// <summary>Gets the identifier, as given to <see cref="IPortalSpaces.Folder" />.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name to show.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the groups that move with it when it is assigned: those of its data, apart from backups.</summary>
    public required IReadOnlyList<string> Groups { get; init; }

    /// <summary>Gets the group of its backups, if it has them, which is assigned separately.</summary>
    public string? BackupGroup { get; init; }
}
