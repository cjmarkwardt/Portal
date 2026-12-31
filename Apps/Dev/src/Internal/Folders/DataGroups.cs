namespace Markwardt.Portal.Dev;

/// <summary>The kinds of large data Dev declares in its manifest, each in the Space portal admins give it.</summary>
internal static class DataGroups
{
    /// <summary>A suite's repositories with its records.</summary>
    public static readonly string Repositories = "repositories";

    /// <summary>A suite's release files.</summary>
    public static readonly string Releases = "releases";

    /// <summary>A suite's attached files.</summary>
    public static readonly string Attachments = "attachments";

    /// <summary>A suite's backups, which have no Space until an admin gives one.</summary>
    public static readonly string Backups = "backups";

    /// <summary>The groups of a suite's data, which move together when a suite is assigned.</summary>
    public static IReadOnlyList<string> OfSuite { get; } = [Repositories, Releases, Attachments];
}
