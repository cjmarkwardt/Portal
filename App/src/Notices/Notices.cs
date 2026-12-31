namespace Markwardt.Portal;

/// <summary>
/// Tells accounts what happened, in the portal and by push, keeping to what each has on and may see.
/// </summary>
internal interface INotices
{
    /// <summary>Tells accounts something of the portal or of a module.</summary>
    /// <param name="module">The module, empty for the portal.</param>
    /// <param name="notice">What to tell.</param>
    /// <param name="userIds">Whom to tell.</param>
    /// <param name="isStanding">Whether it is of a condition that lasts, which an account is told of only once.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <exception cref="ArgumentException">There is no such kind.</exception>
    Task Send(string module, PortalNotice notice, IReadOnlyCollection<string> userIds, bool isStanding = false, CancellationToken cancellation = default);

    /// <summary>Lists the notices of an account.</summary>
    Task<NoticesView> List(string userId, CancellationToken cancellation = default);

    /// <summary>Lists the kinds an account can turn on or off.</summary>
    Task<NoticePreferencesView> Preferences(string userId, CancellationToken cancellation = default);

    /// <summary>Turns a kind on or off for an account.</summary>
    /// <exception cref="PortalException">The account has no such kind.</exception>
    Task Choose(string userId, NoticeChoiceRequest choice, CancellationToken cancellation = default);

    /// <summary>Notes what a page of an account shows, which marks what is of it as read and keeps more from being added.</summary>
    /// <param name="userId">Who looks.</param>
    /// <param name="tab">Which page of theirs.</param>
    /// <param name="module">The module whose address the page is at, empty for the portal's.</param>
    /// <param name="things">What it shows.</param>
    /// <param name="cancellation">Cancels the request.</param>
    Task Look(string userId, string tab, string module, IReadOnlyCollection<string> things, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Notices(INoticeStore store, INoticeKinds kinds, IScreens screens, IPushService push, IUserStore users, IAccessService access, IAppStore apps, PortalConfig config) : INotices
{
    private readonly int longestTitle = 200;

    private readonly int longestText = 500;

    /// <inheritdoc />
    public async Task Send(string module, PortalNotice notice, IReadOnlyCollection<string> userIds, bool isStanding = false, CancellationToken cancellation = default)
    {
        NoticeKind kind = kinds.Find(module, notice.Kind) ?? throw new ArgumentException($"There is no notice kind '{notice.Kind}'.", nameof(notice));
        string title = Shorten(notice.Title, longestTitle);
        string text = Shorten(notice.Text, longestText);
        string? address = null;
        foreach (string userId in userIds.Distinct())
        {
            if (await users.Find(userId, cancellation) is not { IsActive: true }
                || !kinds.Reaches(await access.For(userId, cancellation), module)
                || (!notice.IsAsked && !await IsOn(userId, kind, cancellation))
                || screens.IsShown(userId, module, notice.Thing))
            {
                continue;
            }

            StoredNotice stored = new() { UserId = userId, Module = module, Kind = kind.Id, Thing = notice.Thing, Scope = notice.Scope, Title = title, Text = text, Path = notice.Path, Names = notice.Names };
            if (await store.Add(stored, isStanding, cancellation) is not { } id)
            {
                continue;
            }

            address ??= await Address(module, cancellation);
            push.Queue(new()
            {
                UserId = userId,
                Title = title,
                Body = text,
                Url = $"{address}/{notice.Path}",
                Tag = $"notice:{module}:{notice.Thing}",
                Notice = id,
            });
        }
    }

    /// <inheritdoc />
    public async Task<NoticesView> List(string userId, CancellationToken cancellation = default)
    {
        Dictionary<string, string> addresses = [];
        List<NoticeRow> rows = [];
        foreach (StoredNotice notice in await store.List(userId, cancellation))
        {
            if (!addresses.TryGetValue(notice.Module, out string? address))
            {
                // The portal's own lead to a dialog, which opens over whatever page is shown.
                addresses[notice.Module] = address = notice.Module == NoticeKinds.Portal ? string.Empty : $"{await Address(notice.Module, cancellation)}/";
            }

            rows.Add(new NoticeRow { Id = notice.Id, Title = notice.Title, Text = notice.Text, Url = $"{address}{notice.Path}", Time = notice.Time, IsRead = notice.IsRead });
        }

        return new NoticesView { Notices = rows };
    }

    /// <inheritdoc />
    public async Task<NoticePreferencesView> Preferences(string userId, CancellationToken cancellation = default)
    {
        List<NoticeKindRow> rows = [];
        foreach (NoticeKind kind in kinds.For(await access.For(userId, cancellation)))
        {
            rows.Add(new NoticeKindRow { Module = kind.Module, Id = kind.Id, Name = kind.Name, IsOn = await IsOn(userId, kind, cancellation) });
        }

        return new NoticePreferencesView { Kinds = rows };
    }

    /// <inheritdoc />
    public async Task Choose(string userId, NoticeChoiceRequest choice, CancellationToken cancellation = default)
    {
        if (kinds.Find(choice.Module, choice.Id) is not { } kind || !kinds.Reaches(await access.For(userId, cancellation), kind.Module))
        {
            throw new PortalException("There is no such kind of notice.");
        }

        await store.Choose(userId, kind.Module, kind.Id, choice.IsOn, cancellation);
    }

    /// <inheritdoc />
    public async Task Look(string userId, string tab, string module, IReadOnlyCollection<string> things, CancellationToken cancellation = default)
    {
        screens.Show(userId, tab, module, things);
        await store.Look(userId, NoticeKinds.Portal, things, cancellation);
        if (module != NoticeKinds.Portal)
        {
            await store.Look(userId, module, things, cancellation);
        }
    }

    private async Task<bool> IsOn(string userId, NoticeKind kind, CancellationToken cancellation)
        => await store.Choice(userId, kind.Module, kind.Id, cancellation) ?? kind.StartsOn;

    private async Task<string> Address(string module, CancellationToken cancellation)
        => module == NoticeKinds.Portal ? config.PortalUrl
            : config.Url((await apps.Find(module, cancellation) ?? throw new InvalidOperationException($"The portal has no module '{module}'.")).Subdomain);

    private string Shorten(string text, int length)
        => text.Length <= length ? text : $"{text[..(char.IsHighSurrogate(text[length - 4]) ? length - 4 : length - 3)]}...";
}
