namespace Markwardt.Portal.Dev;

/// <summary>Requests about the viewer and what is set for all of Dev.</summary>
/// <param name="store">The state.</param>
/// <param name="access">The permissions.</param>
/// <param name="notifier">The notifications.</param>
/// <param name="outbox">The requests to the worker.</param>
/// <param name="worker">The worker.</param>
/// <param name="folders">The folders of the computer.</param>
internal sealed class DevHandlers(IStore store, IAccess access, INotifier notifier, IOutbox outbox, IWorkerClient worker, IFolderBrowser folders) : IHandlers
{
    // The renderer wants a flowchart's header on a line of its own, without the semicolon Mermaid allows.
    private readonly Regex flowHeader = new(@"\A(\s*(?:graph|flowchart)(?:[ \t]+[A-Za-z]{2})?)[ \t]*;");

    private readonly TimeSpan wait = TimeSpan.FromSeconds(25);

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<GetSession, Session>(Session);
        rpc.Add<WaitChanges, WaitResult>(async (request, _, cancellation) => new() { Version = await store.Wait(request.After, wait, cancellation) });
        rpc.Run<GetDevSettings, DevSettings>((_, caller) =>
        {
            RequireSettings(caller);
            DevSettings settings = store.Global.Meta.Settings;
            return settings with { HasImageKey = !string.IsNullOrEmpty(settings.ImageKey), ImageKey = null };
        });
        rpc.Do<SaveDevSettings>(Save);
        rpc.Add<GetIsolation, IsolationSetup>(async (_, caller, cancellation) =>
        {
            RequireSettings(caller);
            return await worker.Send(new CheckIsolation(), cancellation);
        });
        rpc.Add<GetMachine, MachineInfo>(async (_, caller, cancellation) =>
        {
            RequireSettings(caller);
            return await worker.Send(new GetMachine(), cancellation);
        });
        rpc.Add<ConfigureIsolation, IsolationSetup>(async (_, caller, cancellation) =>
        {
            RequireSettings(caller);
            return await worker.Send(new SetUpIsolation(), cancellation);
        });
        rpc.Add<ManageProviders, ProviderList>(async (request, caller, cancellation) =>
        {
            RequireSettings(caller);

            // Subscriptions are signed in where their engines are edited.
            return request.Action is ProviderAction.Check or ProviderAction.Install
                ? await worker.Send(new RunProviderAction { Action = request.Action, Provider = request.Provider }, cancellation)
                : throw new DevException("Sign in where the engine is edited.");
        });
        rpc.Run<ListFolders, FolderListing>((request, caller) =>
        {
            RequireFolders(caller);
            return folders.List(request.Path, request.ShowHidden);
        });
        rpc.Run<CheckFolder, FolderCheck>((request, caller) =>
        {
            RequireFolders(caller);
            return folders.Check(request.Path, request.Writes);
        });
        rpc.Run<CreateFolder, TextResult>((request, caller) =>
        {
            RequireFolders(caller);
            return new() { Text = folders.Create(request.Parent, request.Name) };
        });
        rpc.Add<DrawDiagram, TextResult>((request, _, _) => Task.FromResult(Draw(request.Source)));
        rpc.Run<GetNotifications, NotificationList>((_, caller) =>
        {
            string userId = caller.Require().Id;
            return new()
            {
                Notifications = [.. store.Global.Notifications.Where(item => item.UserId == userId).OrderByDescending(item => item.Time)
                    .Select(item => new Notification { Id = item.Id, Title = item.Title, Text = item.Text, Url = item.Url, Time = item.Time, IsRead = item.IsRead })],
            };
        });
        rpc.Do<ReadNotifications>((_, caller) =>
        {
            string userId = caller.Require().Id;
            foreach (NotificationData item in store.Global.Notifications.Where(item => item.UserId == userId))
            {
                item.IsRead = true;
            }
        });
        rpc.Do<Subscribe>(Subscribe);
        rpc.Do<Unsubscribe>((request, caller) =>
        {
            string userId = caller.Require().Id;
            foreach (SubscriptionData item in store.Global.Subscriptions.Where(item => item.UserId == userId && item.Endpoint == request.Endpoint).ToList())
            {
                store.Global.Subscriptions.Remove(item.Id);
            }
        });
    }

    private Session Session(GetSession request, Caller caller)
    {
        PortalUser? user = caller.User;
        return new()
        {
            User = user is null ? null : new()
            {
                Id = user.Id,
                Name = user.Name.Length > 0 ? user.Name : user.Email,
                Email = user.Email,
                IsVerified = user.IsVerified,
                IsPortalAdmin = user.IsAdmin,
            },
            PortalUrl = caller.PortalUrl,
            SignInUrl = $"{caller.AppUrl.TrimEnd('/')}/{DevRoutes.SignIn}",
            Apps = [.. caller.Apps.Select(app => new AppLink { Name = app.Name, Url = app.Url })],
            CanCreateSuites = user?.Can("create-suites") == true,
            CanManageDev = user?.Can("settings") == true,
            CanInviteAccounts = user?.Can("invite") == true,
            PushKey = user is null ? null : notifier.PushKey(),
            DictationAvailable = user is not null && store.Global.Meta.Settings.DictationEnabled,
            Unread = user is null ? 0 : store.Global.Notifications.Count(item => item.UserId == user.Id && !item.IsRead),
            Assumed = Assumed(caller),
        };
    }

    private AssumedRole? Assumed(Caller caller)
        => caller.Assumption is { } taken && store.Suite(taken.SuiteId) is { } suite && access.Assumed(suite.Data, caller.Id) is { } role
            ? new() { SuiteId = suite.Id, SuiteName = suite.Data.Name, Role = role, Lower = access.Lower(suite.Data, caller.Id) }
            : null;

    private void RequireSettings(Caller caller)
    {
        if (!caller.Require().Can("settings"))
        {
            throw DevException.Forbidden("That takes the portal permission to set up Dev.");
        }
    }

    private void Save(SaveDevSettings request, Caller caller)
    {
        RequireSettings(caller);
        DevSettings next = request.Settings;
        // Nothing set follows the computer.
        if (next.VmCpus is < 0 or > 256 || next.VmMemoryGb is < 0 or > 4096 || next.VmDiskGb is < 0 or (> 0 and < 10) or > 10_000 || next.SuiteDiskGb is < 0 or > 100_000
            || next.ImageService is not ("none" or "openai" or "local"))
        {
            throw new DevException("A value is out of range.");
        }

        DevSettings saved = store.Global.Meta.Settings;
        store.Global.Meta.Settings = next with
        {
            ImageKey = next.ImageKey is null ? saved.ImageKey : next.ImageKey.Length == 0 ? null : next.ImageKey.Trim(),
            HasImageKey = false,
        };
        outbox.Add(store.Global.Meta.Settings.ToWorker());
    }

    // Choosing where suites and backups go is what lets someone see the computer's folders.
    private void RequireFolders(Caller caller)
    {
        PortalUser user = caller.Require();
        if (!user.Can("create-suites") && !user.Can("settings") && !store.Suites.Any(suite => access.IsOwner(suite.Data, user.Id)))
        {
            throw DevException.Forbidden();
        }
    }

    private TextResult Draw(string source)
    {
        if (source.Length > 20_000)
        {
            throw new DevException("The diagram is too large to draw.");
        }

        try
        {
            return new() { Text = Mermaider.MermaidRenderer.RenderSvg(flowHeader.Replace(source, "$1\n", 1)) };
        }
        catch (Exception exception)
        {
            throw new DevException($"The diagram cannot be drawn: {exception.Message}");
        }
    }

    private void Subscribe(Subscribe request, Caller caller)
    {
        string userId = caller.Require().Id;
        if (!Uri.TryCreate(request.Endpoint, UriKind.Absolute, out Uri? endpoint) || endpoint.Scheme != Uri.UriSchemeHttps || request.Endpoint.Length > 2000
            || request.P256dh.Length is < 80 or > 100 || request.Auth.Length is < 16 or > 40)
        {
            throw new DevException("That is not a push subscription.");
        }

        foreach (SubscriptionData old in store.Global.Subscriptions.Where(item => item.Endpoint == request.Endpoint)
            .Concat(store.Global.Subscriptions.Where(item => item.UserId == userId).Skip(20)).ToList())
        {
            store.Global.Subscriptions.Remove(old.Id);
        }

        store.Global.Subscriptions.Add(new() { Id = Ids.New(), UserId = userId, Endpoint = request.Endpoint, P256dh = request.P256dh, Auth = request.Auth });
    }
}
