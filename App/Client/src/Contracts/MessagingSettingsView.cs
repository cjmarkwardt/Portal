namespace Markwardt.Portal.Api;

/// <summary>
/// The limits on messages.
/// </summary>
public sealed record MessagingSettingsView
{
    /// <summary>Gets how many megabytes of files may be sent in a day.</summary>
    public int FileDayMegabytes { get; init; } = 200;

    /// <summary>Gets how many megabytes of files may be sent in a week.</summary>
    public int FileWeekMegabytes { get; init; } = 500;

    /// <summary>Gets how many megabytes one file may be.</summary>
    public int FileMegabytes { get; init; } = 100;

    /// <summary>Gets how many accounts that are strangers to one may be messaged in a day, where zero is any number.</summary>
    public int StrangersADay { get; init; } = 10;
}
