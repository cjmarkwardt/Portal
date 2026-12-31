namespace Markwardt.Portal.Dev;

/// <summary>Writes what Dev holds about an account into the Download My Data zip.</summary>
internal interface IAccountExport
{
    /// <summary>Writes it.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="export">The zip.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    /// <exception cref="DevException">Something could not be reached, so what was written is not everything.</exception>
    Task Write(string userId, IPortalExport export, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
internal sealed class AccountExport(IStore store) : IAccountExport
{
    private readonly JsonSerializerOptions format = new(DevJson.Options) { WriteIndented = true };

    /// <inheritdoc />
    public async Task Write(string userId, IPortalExport export, CancellationToken cancellation = default)
    {
        (Dictionary<string, string> texts, List<(string Name, string Path)> files, bool isWhole) = await store.Run(() => Gather(userId), cancellation);
        foreach ((string name, string json) in texts)
        {
            await using Stream stream = await export.Create(name, cancellation);
            await stream.WriteAsync(Encoding.UTF8.GetBytes(json), cancellation);
        }

        foreach ((string name, string path) in files.Where(file => File.Exists(file.Path)))
        {
            await using FileStream source = File.OpenRead(path);
            await using Stream stream = await export.Create(name, cancellation);
            await source.CopyToAsync(stream, cancellation);
        }

        if (!isWhole)
        {
            throw new DevException("Some suites cannot be reached, so their part is missing.", 503);
        }
    }

    private (Dictionary<string, string> Texts, List<(string Name, string Path)> Files, bool IsWhole) Gather(string userId)
    {
        List<object> suites = [];
        List<object> reports = [];
        List<object> comments = [];
        List<object> prompts = [];
        List<object> help = [];
        List<(string Name, string Path)> files = [];
        bool isWhole = store.Global.Suites.All(entry => entry.IsOld || store.Suite(entry.Id) is not null);
        foreach (SuiteState suite in store.Suites)
        {
            SuiteData data = suite.Data;
            if (data.Members.GetValueOrDefault(userId) is { } member)
            {
                suites.Add(new { suite = data.Name, role = member.Role.ToString(), productRoles = member.ProductRoles.ToDictionary(role => suite.Products.Find(role.Key)?.Name ?? role.Key, role => role.Value.ToString()), tracked = data.TrackerIds.Contains(userId) });
            }

            if (suite.Help.Find(userId) is { } chat)
            {
                help.Add(new { suite = data.Name, messages = chat.Messages });
            }

            foreach (ChangeData change in suite.Changes)
            {
                var about = new { suite = data.Name, product = suite.Products.Find(change.ProductId)?.Name, change = change.Number, title = change.Title };
                if ((change.ReportWriterId ?? change.ReporterId) == userId)
                {
                    reports.Add(new { about, text = change.Report, created = change.Created });
                }

                comments.AddRange(change.Comments.Where(comment => comment.AuthorId == userId).Select(comment => new { about, text = comment.Text, time = comment.Time, file = comment.File, line = comment.Line }));
                prompts.AddRange(change.Thread.Where(entry => entry.Kind == ThreadEntryKind.Prompt && (entry.WriterId ?? entry.AuthorId) == userId)
                    .Select(entry => new { about, text = entry.Text, time = (DateTimeOffset?)entry.Time, state = "Sent" }));
                prompts.AddRange(change.Prepared.Concat(change.Queued).Where(prompt => prompt.AuthorId == userId)
                    .Select(prompt => new { about, text = prompt.Text, time = (DateTimeOffset?)null, state = change.Queued.Contains(prompt) ? "Queued" : "Saved" }));
            }

            if (suite.AttachmentRoot is { } folder)
            {
                files.AddRange(suite.Attachments.Where(file => file.UserId == userId).Select(file => ($"attachments/{file.Id}/{Path.GetFileName(file.Name)}", Path.Combine(folder, file.Id))));
            }
            else
            {
                isWhole = false;
            }
        }

        Dictionary<string, string> texts = new()
        {
            ["engines.json"] = Json(store.Global.Engines.Where(engine => engine.OwnerId == userId).Select(engine => new { engine.Name, provider = engine.Provider.ToString(), engine.Server, computer = store.Global.Runners.Find(engine.ComputerId)?.Name })),
            ["image-engines.json"] = Json(store.Global.ImageEngines.Where(engine => engine.OwnerId == userId).Select(engine => new { engine.Name, engine.Model, engine.Server, computer = store.Global.Runners.Find(engine.ComputerId)?.Name })),
            ["agents.json"] = Json(store.Global.Agents.Where(agent => agent.OwnerId == userId).Select(agent => new { agent.Name, agent.Levels })),
            ["runners.json"] = Json(store.Global.Runners.Where(runner => runner.UserId == userId && !runner.IsRemoved).Select(runner => new { runner.Name, runner.Platform, runner.LastSeen })),
            ["notifications.json"] = Json(store.Global.Notifications.Where(item => item.UserId == userId).Select(item => new { item.Title, item.Text, item.Url, item.Time })),
            ["push-subscriptions.json"] = Json(store.Global.Subscriptions.Where(item => item.UserId == userId).Select(item => new { item.Endpoint })),
            ["suites.json"] = Json(suites),
            ["reports.json"] = Json(reports),
            ["comments.json"] = Json(comments),
            ["prompts.json"] = Json(prompts),
            ["help.json"] = Json(help),
        };
        return (texts, files, isWhole);
    }

    private string Json<T>(T value)
        => JsonSerializer.Serialize(value, format);
}
