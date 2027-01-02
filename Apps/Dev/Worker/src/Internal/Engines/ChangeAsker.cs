namespace Markwardt.Portal.Dev.Worker;

/// <summary>Asks engines questions about changes and lines, whose files they read and cannot alter.</summary>
internal interface IChangeAsker
{
    /// <summary>Asks a question and waits for the answer.</summary>
    /// <param name="request">The question.</param>
    /// <param name="cancellation">Gives the question up.</param>
    /// <returns>The answer.</returns>
    Task<EngineAnswer> Ask(AskAbout request, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="sandbox">Shows the files.</param>
/// <param name="copies">The copies that are read.</param>
/// <param name="folders">Removes folders.</param>
/// <param name="engine">The AI.</param>
/// <param name="events">Is told while a question waits.</param>
/// <param name="journals">Passes on what the AI asks of journals.</param>
internal sealed class ChangeAsker(ISandbox sandbox, ICopyStore copies, IFolders folders, IEngine engine, IEventLog events, IJournalDesk journals) : IChangeAsker
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> gates = new();

    /// <inheritdoc />
    public async Task<EngineAnswer> Ask(AskAbout request, CancellationToken cancellation = default)
    {
        // A question given up may still be letting go of the files the next one of its chat is shown in the same place.
        SemaphoreSlim gate = gates.GetOrAdd($"{request.Suite.Key}/{request.SessionId}", _ => new(1, 1));
        await gate.WaitAsync(cancellation);
        try
        {
            SuiteSpace space = await sandbox.Open(request.Suite, cancellation);
            return await Ask(space, request, cancellation);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<EngineAnswer> Ask(SuiteSpace space, AskAbout request, CancellationToken cancellation)
    {
        string notes = space.Build($"{request.SessionId}-notes");
        List<IHeldFolder> held = [];
        try
        {
            List<UsedFolder> shown = [];
            foreach (ProductSource product in request.Products)
            {
                string commit = product.Commit ?? throw new WorkerException("A question needs to know which files it is about.");
                IHeldFolder folder = held.Count == 0 && request.ChangeId is { } changeId
                    ? await copies.ReadChange(space, changeId, product.ProductId, product.LineId, commit, cancellation)
                    : await copies.Read(space, product.ProductId, product.LineId, commit, cancellation);
                held.Add(folder);
                shown.Add(new() { Name = product.Name.AsName(), Folder = folder.Folder });
            }

            List<string> told = [];
            if (request.Record is { Length: > 0 } record)
            {
                await using MemoryStream content = new(Encoding.UTF8.GetBytes(record));
                await space.Machine.Must(new MachineCommand { Arguments = ["sh", "-c", "mkdir -p \"$1\" && cat > \"$1/history.md\"", "sh", notes], Input = content }, cancellation);
                shown.Add(new() { Name = ".attachments", Folder = notes });
                told.Add("Everything said and done on the change so far is in `.attachments/history.md`.");
            }

            await using IWorkEnvironment environment = await sandbox.Browse(space, request.SessionId, shown, cancellation);
            EngineTask task = new()
            {
                Kind = EngineTaskKind.Chat,
                ChangeId = request.SessionId,
                Engine = request.Engine,
                Helpers = request.Helpers,
                HelpsItself = request.HelpsItself,
                Environment = environment,
                Instructions = $"{request.Instructions}\nFollow what `{shown[0].Name}/AGENTS.md` or `{shown[0].Name}/CLAUDE.md` says of the product where it bears on an answer.",
                History = request.History,
                Missed = request.Missed,
                Journals = new(journals, request.JobId, request.Journals),
                Notes = told,
            };
            return await engine.Ask(task, request.Prompt, request.Shape, waiting: isWaiting => events.Tell(request.JobId, isWaiting), cancellation: cancellation);
        }
        finally
        {
            held.ForEach(folder => folder.Dispose());
            await folders.Remove(space, [notes], CancellationToken.None);
            if (request.IsOnce)
            {
                await engine.Forget(request.SessionId, CancellationToken.None);
            }
        }
    }
}
