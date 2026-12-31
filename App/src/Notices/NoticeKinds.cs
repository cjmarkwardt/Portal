namespace Markwardt.Portal;

/// <summary>
/// The kinds of notices there are: the portal's own, which are for administrators, and those modules declare.
/// </summary>
internal interface INoticeKinds
{
    /// <summary>Finds a kind.</summary>
    NoticeKind? Find(string module, string id);

    /// <summary>Lists the kinds someone may be told of.</summary>
    IReadOnlyList<NoticeKind> For(Access access);

    /// <summary>Tells whether someone may be told anything of a module.</summary>
    /// <param name="access">What their roles let them do.</param>
    /// <param name="module">The module, empty for the portal.</param>
    bool Reaches(Access access, string module);
}

/// <inheritdoc />
internal sealed class NoticeKinds(IModuleCatalog catalog) : INoticeKinds
{
    /// <summary>Gets what the portal's own notices are kept under, in place of a module.</summary>
    public static string Portal { get; } = string.Empty;

    /// <summary>Gets the kind of an account waiting for approval.</summary>
    public static string Accounts { get; } = "accounts";

    /// <summary>Gets the kind of a reported message.</summary>
    public static string Reports { get; } = "reports";

    /// <summary>Gets the kind of a Space low on room or out of reach.</summary>
    public static string Storage { get; } = "storage";

    /// <summary>Gets the kind of a failing portal backup.</summary>
    public static string Backups { get; } = "backups";

    /// <summary>Gets the kind of an update being there.</summary>
    public static string Updates { get; } = "updates";

    private readonly IReadOnlyList<NoticeKind> all =
    [
        new() { Module = Portal, Id = Accounts, Name = "Waiting Accounts", StartsOn = true },
        new() { Module = Portal, Id = Reports, Name = "Reported Messages", StartsOn = true },
        new() { Module = Portal, Id = Storage, Name = "Low Storage", StartsOn = true },
        new() { Module = Portal, Id = Backups, Name = "Portal Backup Failures", StartsOn = true },
        new() { Module = Portal, Id = Updates, Name = "Updates Available" },
        .. catalog.Modules.SelectMany(module => module.Manifest.NoticeKinds.Select(kind => new NoticeKind { Module = module.Id, Id = kind.Id, Name = kind.Name, StartsOn = kind.StartsOn })),
    ];

    /// <inheritdoc />
    public NoticeKind? Find(string module, string id)
        => all.FirstOrDefault(kind => kind.Module == module && kind.Id == id);

    /// <inheritdoc />
    public IReadOnlyList<NoticeKind> For(Access access)
        => [.. all.Where(kind => Reaches(access, kind.Module))];

    /// <inheritdoc />
    public bool Reaches(Access access, string module)
        => module == Portal ? access.IsAdmin : catalog.Find(module) is { } built && access.CanOpen(built.Manifest);
}
