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
        List<object> sideChats = [];
        List<object> notes = [];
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

            foreach (ChatData side in suite.Chats.Where(side => side.OwnerId == userId || side.Entries.Any(entry => entry.AuthorId == userId)))
            {
                sideChats.Add(new { suite = data.Name, change = suite.Changes.Find(side.ChangeId)?.Number, line = suite.Lines.Find(side.LineId) is { } line ? $"{suite.Products.Find(line.ProductId)?.Name} {line.Major}.{line.Minor}" : null, mission = side.CycleId is null ? null : suite.Products.SelectMany(product => product.Cycles).FirstOrDefault(cycle => cycle.Id == side.CycleId)?.Name, shared = side.IsShared, messages = side.Entries.Where(entry => entry.AuthorId == userId || side.OwnerId == userId).Select(entry => new { entry.IsAnswer, entry.Text, entry.Time }) });
            }

            notes.AddRange(suite.Notes.Where(note => note.AuthorId == userId)
                .Select(note => new { suite = data.Name, product = suite.Products.Find(note.ProductId)?.Name, text = note.Text, details = note.Details, time = note.Time }));

            foreach (ProductData product in suite.Products)
            {
                foreach (CycleData cycle in product.Cycles)
                {
                    var about = new { suite = data.Name, product = product.Name, mission = cycle.Name };
                    comments.AddRange((suite.CycleRuns.Find(cycle.Id)?.Comments ?? []).Where(comment => comment.AuthorId == userId).Select(comment => new { about, text = comment.Text, time = comment.Time }));
                }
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
            ["engines.json"] = Json(store.Global.Engines.Where(engine => engine.OwnerId == userId).Select(engine => new { engine.Name, provider = engine.Provider.ToString(), engine.Address, engine.Server, computer = store.Global.Runners.Find(engine.ComputerId)?.Name })),
            ["image-engines.json"] = Json(store.Global.ImageEngines.Where(engine => engine.OwnerId == userId).Select(engine => new { engine.Name, engine.FastModel, engine.StrongModel, engine.Server, computer = store.Global.Runners.Find(engine.ComputerId)?.Name })),
            ["agents.json"] = Json(store.Global.Agents.Where(agent => agent.OwnerId == userId).Select(agent => new { agent.Name, agent.Groups, agent.ImageEngineId, agent.ImageQuality, agent.EditsImages, agent.MaxSessions, agent.Helpers, agent.HelpsItself })),
            ["runners.json"] = Json(store.Global.Runners.Where(runner => runner.UserId == userId && !runner.IsRemoved).Select(runner => new { runner.Name, runner.Platform, runner.LastSeen })),
            ["suites.json"] = Json(suites),
            ["git-tokens.json"] = Json(store.Global.GitTokens.Where(token => token.UserId == userId).Select(token => new { token.Name, token.Created })),
            ["reports.json"] = Json(reports),
            ["comments.json"] = Json(comments),
            ["prompts.json"] = Json(prompts),
            ["help.json"] = Json(help),
            ["side-chats.json"] = Json(sideChats),
            ["journal-notes.json"] = Json(notes),
        };
        return (texts, files, isWhole);
    }

    private string Json<T>(T value)
        => JsonSerializer.Serialize(value, format);
}
