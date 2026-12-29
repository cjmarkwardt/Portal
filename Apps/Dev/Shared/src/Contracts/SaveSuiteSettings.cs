namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Saves name, access, status interval and backups.
/// </summary>
public sealed record SaveSuiteSettings : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>The lowest role that gets the source of products.</summary>
    public required Role SourceRole { get; init; }

    /// <summary>Whether everyone gets the releases of products.</summary>
    public required bool IsPublic { get; init; }

    /// <summary>Minutes between status updates.</summary>
    public required int StatusMinutes { get; init; }

    /// <summary>The folder backups go to, or empty for none.</summary>
    public string BackupLocation { get; init; } = "";

    /// <summary>Hours between backups.</summary>
    public required int BackupHours { get; init; }

    /// <summary>Whether developers can add local engines; turning it off takes all of them out of the suite.</summary>
    public bool IsLocalOn { get; init; } = true;
}
