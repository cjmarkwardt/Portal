namespace Markwardt.Portal.Dev;

/// <summary>
/// How much those below Developer, or with no role, may attach in a day and in a week, over all suites, by account
/// and by address; only within <see cref="IStore.Run{T}" />.
/// </summary>
internal interface IUploadLimits
{
    /// <summary>The bytes someone may still attach, as whichever limit runs out first says.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="address">The hash of the address, or null for none.</param>
    /// <returns>The bytes.</returns>
    long Left(string userId, string? address);

    /// <summary>Counts what was attached, which deleting it later does not give back.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="address">The hash of the address, or null for none.</param>
    /// <param name="size">The bytes.</param>
    void Count(string userId, string? address, long size);

    /// <summary>Forgets what is older than a week.</summary>
    void Expire();
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="portal">Holds the module's settings, which portal admins fill in.</param>
/// <param name="time">The clock.</param>
internal sealed class UploadLimits(IStore store, [FromKeyedServices(DevModule.Key)] IPortal portal, TimeProvider time) : IUploadLimits
{
    private readonly long megabyte = 1024 * 1024;
    private readonly TimeSpan day = TimeSpan.FromDays(1);
    private readonly TimeSpan week = TimeSpan.FromDays(7);

    /// <inheritdoc />
    public long Left(string userId, string? address)
    {
        DateTimeOffset now = time.GetUtcNow();
        long Used(TimeSpan span, Func<UploadData, bool> of)
            => store.Global.Uploads.Where(upload => upload.Time > now - span && of(upload)).Sum(upload => upload.Size);
        long Under(TimeSpan span, long limit)
            => limit - Math.Max(Used(span, upload => upload.UserId == userId), address is null ? 0 : Used(span, upload => upload.Address == address));

        return Math.Max(0, Math.Min(Under(day, Setting("daily-upload-mb", 200)), Under(week, Setting("weekly-upload-mb", 500))));
    }

    /// <inheritdoc />
    public void Count(string userId, string? address, long size)
        => store.Global.Uploads.Add(new() { Id = Ids.New(), UserId = userId, Address = address, Size = size, Time = time.GetUtcNow() });

    /// <inheritdoc />
    public void Expire()
    {
        DateTimeOffset before = time.GetUtcNow() - week;
        foreach (UploadData old in store.Global.Uploads.Where(upload => upload.Time <= before).ToList())
        {
            store.Global.Uploads.Remove(old.Id);
        }
    }

    // What is not a number leaves the limit as it is to begin with, rather than none.
    private long Setting(string id, long usual)
        => (long.TryParse(portal.Setting(id), out long given) && given >= 0 ? Math.Min(given, int.MaxValue) : usual) * megabyte;
}
