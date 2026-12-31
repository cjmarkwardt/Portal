namespace Markwardt.Portal;

/// <summary>
/// The limits administrators set on messages.
/// </summary>
internal interface IMessagePolicy
{
    /// <summary>Reads the limits.</summary>
    Task<MessagingSettingsView> Settings(CancellationToken cancellation = default);

    /// <summary>Changes the limits.</summary>
    Task Configure(MessagingSettingsView changed, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class MessagePolicy(ISettingsStore settings) : IMessagePolicy
{
    private readonly string daySetting = "messages.file_day";

    private readonly string weekSetting = "messages.file_week";

    private readonly string fileSetting = "messages.file_size";

    private readonly string strangerSetting = "messages.strangers";

    /// <inheritdoc />
    public async Task<MessagingSettingsView> Settings(CancellationToken cancellation = default)
    {
        MessagingSettingsView standard = new();
        return new MessagingSettingsView
        {
            FileDayMegabytes = await Number(daySetting, standard.FileDayMegabytes, cancellation),
            FileWeekMegabytes = await Number(weekSetting, standard.FileWeekMegabytes, cancellation),
            FileMegabytes = await Number(fileSetting, standard.FileMegabytes, cancellation),
            StrangersADay = await Number(strangerSetting, standard.StrangersADay, cancellation),
        };
    }

    /// <inheritdoc />
    public async Task Configure(MessagingSettingsView changed, CancellationToken cancellation = default)
    {
        if (new[] { changed.FileDayMegabytes, changed.FileWeekMegabytes, changed.FileMegabytes }.Any(limit => limit is < 1 or > 1_000_000) || changed.StrangersADay is < 0 or > 1_000_000)
        {
            throw new PortalException("A limit is a number of up to a million.");
        }

        await Set(daySetting, changed.FileDayMegabytes, cancellation);
        await Set(weekSetting, changed.FileWeekMegabytes, cancellation);
        await Set(fileSetting, changed.FileMegabytes, cancellation);
        await Set(strangerSetting, changed.StrangersADay, cancellation);
    }

    private async Task<int> Number(string name, int standard, CancellationToken cancellation)
        => int.TryParse(await settings.Get(name, cancellation), CultureInfo.InvariantCulture, out int value) ? value : standard;

    private Task Set(string name, int value, CancellationToken cancellation)
        => settings.Set(name, value.ToString(CultureInfo.InvariantCulture), cancellation);
}
