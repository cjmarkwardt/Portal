namespace Markwardt.Portal.Dev;

/// <summary>The kinds of notices Dev sends, which each user turns on or off.</summary>
internal static class NoticeKinds
{
    /// <summary>Gets the kind of what waits for the one told.</summary>
    public static string Needs { get; } = "needs";

    /// <summary>Gets the kind of what someone started finishing or failing.</summary>
    public static string Started { get; } = "started";

    /// <summary>Gets the kind of a failed backup of a suite.</summary>
    public static string Backups { get; } = "backups";

    /// <summary>Gets the kind of reports waiting to be triaged.</summary>
    public static string Reports { get; } = "reports";

    /// <summary>Gets the kind of what happens to a change someone made, reported or follows.</summary>
    public static string Activity { get; } = "activity";

    /// <summary>Gets the kinds, as the manifest declares them.</summary>
    public static IReadOnlyList<ManifestNoticeKind> All { get; } =
    [
        new() { Id = Needs, Name = "Needs You", StartsOn = true },
        new() { Id = Started, Name = "What I Started", StartsOn = true },
        new() { Id = Backups, Name = "Suite Backup Failures", StartsOn = true },
        new() { Id = Reports, Name = "New Reports" },
        new() { Id = Activity, Name = "Activity On My Changes" },
    ];
}
