namespace Markwardt.Portal.Dev.Worker;

/// <summary>Reads when the windows of a Claude subscription reset, where Live AI does not say.</summary>
internal interface IUsageResets
{
    /// <summary>Gives each window that lacks a reset time the one Claude Code reports for it.</summary>
    /// <param name="windows">The windows read.</param>
    /// <param name="variables">Variables that make Claude Code use the sign-in the windows are of.</param>
    /// <param name="cancellation">Cancels the read.</param>
    /// <returns>The windows, unchanged where no time is found.</returns>
    Task<IReadOnlyList<UsageWindow>> Fill(IReadOnlyList<UsageWindow> windows, IReadOnlyDictionary<string, string>? variables = null, CancellationToken cancellation = default);
}

/// <summary>
/// Live AI 2.3.1 misses a reset time in the report of <c>/usage</c> that names a year or follows how far along the
/// window is.
/// </summary>
/// <param name="cli">Runs Claude Code.</param>
/// <param name="time">The clock.</param>
internal sealed class UsageResets(IProviderCli cli, TimeProvider time) : IUsageResets
{
    private readonly TimeSpan limit = TimeSpan.FromSeconds(30);

    private readonly Regex line = new(
        @"^Current (?:session|week \((?<name>[^)\r\n]+)\)):[^\r\n]*?\bresets\s+(?:(?<month>[A-Za-z]{3,9})\s+(?<day>\d{1,2}),?\s+(?:(?<year>\d{4}),?\s+)?)?(?:at\s+)?(?<hour>\d{1,2})(?::(?<minute>\d{2}))?\s*(?<half>am|pm)(?:\s*\((?<zone>[^)\r\n]+)\))?",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Multiline);

    /// <inheritdoc />
    public async Task<IReadOnlyList<UsageWindow>> Fill(IReadOnlyList<UsageWindow> windows, IReadOnlyDictionary<string, string>? variables = null, CancellationToken cancellation = default)
    {
        if (windows.All(window => window.Resets is not null))
        {
            return windows;
        }

        CliResult result;
        try
        {
            result = await cli.Run(cli.Find("claude"), ["-p", "/usage", "--strict-mcp-config", "--no-session-persistence"], limit, variables, cancellation);
        }
        catch (Win32Exception)
        {
            return windows;
        }

        Dictionary<string, DateTimeOffset> resets = [];
        foreach (Match match in line.Matches(result.Output))
        {
            if (Reset(match) is { } at)
            {
                resets.TryAdd(Name(match.Groups["name"]), at);
            }
        }

        return [.. windows.Select(window => window.Resets is null && resets.TryGetValue(window.Name, out DateTimeOffset at) ? window with { Resets = at } : window)];
    }

    // As Live AI names the windows.
    private string Name(Group name)
        => !name.Success ? "Session"
            : name.Value.Trim().Equals("all models", StringComparison.OrdinalIgnoreCase) ? "Week"
            : $"Week ({name.Value.Trim()})";

    // A time without a date or a date without a year is the next one there is.
    private DateTimeOffset? Reset(Match match)
    {
        TimeZoneInfo zone = TimeZoneInfo.TryFindSystemTimeZoneById(match.Groups["zone"].Value, out TimeZoneInfo? named) ? named : TimeZoneInfo.Local;
        DateTimeOffset now = time.GetUtcNow();
        DateTime today = TimeZoneInfo.ConvertTime(now, zone).Date;
        TimeSpan clock = new(
            (int.Parse(match.Groups["hour"].Value, CultureInfo.InvariantCulture) % 12) + (match.Groups["half"].Value.Equals("pm", StringComparison.OrdinalIgnoreCase) ? 12 : 0),
            match.Groups["minute"].Success ? int.Parse(match.Groups["minute"].Value, CultureInfo.InvariantCulture) : 0,
            0);
        DateTimeOffset At(DateTime day)
            => new(day + clock, zone.GetUtcOffset(day + clock));

        if (!match.Groups["month"].Success)
        {
            return At(today) >= now ? At(today) : At(today.AddDays(1));
        }

        string year = match.Groups["year"].Success ? match.Groups["year"].Value : today.Year.ToString(CultureInfo.InvariantCulture);
        if (!DateTime.TryParseExact($"{match.Groups["month"].Value} {match.Groups["day"].Value} {year}", ["MMM d yyyy", "MMMM d yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date))
        {
            return null;
        }

        return match.Groups["year"].Success || At(date) >= now.AddDays(-1) ? At(date) : At(date.AddYears(1));
    }
}
