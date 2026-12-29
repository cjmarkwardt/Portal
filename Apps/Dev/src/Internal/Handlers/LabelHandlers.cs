namespace Markwardt.Portal.Dev;

/// <summary>Requests about labels.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="briefs">The default engines.</param>
/// <param name="limits">The engine limits.</param>
/// <param name="adviser">Words the question for suggestions and reads the answer.</param>
/// <param name="worker">The worker.</param>
internal sealed class LabelHandlers(IStore store, IGuard guard, IAccess access, IBriefs briefs, IEngineLimits limits, ILabelAdviser adviser, IWorkerClient worker) : IHandlers
{
    // Whoever asked waits on the page, and what is in front of the portal gives up not long after.
    private readonly TimeSpan patience = TimeSpan.FromSeconds(90);

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<SaveLabel, IdResult>(Save);
        rpc.Do<RemoveLabel>(Remove);
        rpc.Add<SuggestLabels, LabelSuggestions>(Suggest);
    }

    private ProductData? Require(SuiteState suite, Caller caller, string? productId)
    {
        if (productId is null)
        {
            guard.Require(suite, caller, PermissionKeys.SuiteLabels);
            return null;
        }

        ProductData product = suite.Products.Find(productId) ?? throw DevException.Missing("The product");
        guard.Require(suite, caller, PermissionKeys.ProductLabels, product);
        return product;
    }

    // The one product of a single product suite has the suite's labels.
    private string? Level(SuiteState suite, string? productId)
        => productId is not null && suite.Sole?.Id == productId ? null : productId;

    private IdResult Save(SaveLabel request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        LabelData? label = suite.Data.Labels.FirstOrDefault(item => item.Id == request.Label.Id);
        if (request.Label.Id.Length > 0 && label is null)
        {
            throw DevException.Missing("The label");
        }

        string? productId = label is null ? Level(suite, request.Label.ProductId) : label.ProductId;
        Require(suite, caller, productId);
        string name = request.Label.Name.Trim();
        if (name.Length is 0 or > 40 || !Regex.IsMatch(request.Label.Color, "^(#[0-9a-fA-F]{3,8}|[a-zA-Z]{3,20})$"))
        {
            throw new DevException("A label needs a name of up to 40 characters and a color.");
        }

        // A label shows beside those of the suite, or of its product, so among them its name tells it apart.
        if (suite.Data.Labels.Any(other => other != label && (other.ProductId == productId || other.ProductId is null || productId is null) && string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new DevException($"There is already a label named '{name}'.");
        }

        if (label is null)
        {
            label = new() { Id = Ids.New(), ProductId = productId };
            suite.Data.Labels.Add(label);
        }

        label.Name = name;
        label.Color = request.Label.Color;
        return new() { Id = label.Id };
    }

    private void Remove(RemoveLabel request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        LabelData label = suite.Data.Labels.FirstOrDefault(item => item.Id == request.LabelId) ?? throw DevException.Missing("The label");
        Require(suite, caller, label.ProductId);
        suite.Data.Labels.Remove(label);
        foreach (ChangeData change in suite.Changes)
        {
            change.LabelIds.Remove(label.Id);
        }
    }

    private async Task<LabelSuggestions> Suggest(SuggestLabels request, Caller caller, CancellationToken cancellation = default)
    {
        AskEngine question = await store.Run(() => Question(request, caller), cancellation);
        EngineAnswer answer;
        using (CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
        {
            limit.CancelAfter(patience);
            try
            {
                answer = await worker.Send(question, limit.Token);
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                throw new DevException("The AI took too long to answer. Try again.");
            }
        }

        LabelSuggestions suggestions = await store.Run(
            () =>
            {
                SuiteState suite = guard.Suite(request.SuiteId, caller);
                Require(suite, caller, Level(suite, request.ProductId));
                if (suite.Data.Engines.FirstOrDefault(engine => engine.Id == question.Engine.EngineId) is { } engine)
                {
                    limits.Record(engine, answer.Tokens, answer.Windows);
                }

                return new LabelSuggestions { Items = adviser.Read(suite, Level(suite, request.ProductId), answer.Text) };
            },
            cancellation);

        // Refused only now, so that what the question used is still counted.
        return answer.Problem is { } problem ? throw new DevException(problem) : suggestions;
    }

    // The module's own work, so it runs on the default engine and needs no permission to use one.
    private AskEngine Question(SuggestLabels request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        ProductData? product = Require(suite, caller, Level(suite, request.ProductId));
        guard.Active(suite);
        EngineData engine = (product is null ? suite.Data.Engines.FirstOrDefault(item => item.Id == suite.Data.DefaultEngineId) : briefs.DefaultEngine(suite, product))
            ?? throw new DevException("Add an engine to the suite to have labels suggested.");
        if (limits.IsOver(engine))
        {
            throw new DevException("The default engine is at its usage limit.");
        }

        (string? model, string? effort) = briefs.Settings(engine, null, null);
        IEnumerable<ChangeData> changes = suite.Changes
            .Where(change => (product is null || change.ProductId == product.Id) && access.Has(suite.Data, caller.Id, PermissionKeys.SeeChanges, suite.Products.Find(change.ProductId)))
            .OrderByDescending(change => change.Updated);
        return new()
        {
            Engine = new() { EngineId = engine.Id, Provider = engine.Provider, ApiKey = engine.ApiKey, SignIn = engine.SignInId, Server = engine.Server, Model = model, Effort = effort },
            Prompt = adviser.Ask(suite, product, changes),
            Instructions = adviser.Instructions,
        };
    }
}
