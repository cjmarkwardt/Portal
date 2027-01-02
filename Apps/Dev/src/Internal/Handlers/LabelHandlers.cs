namespace Markwardt.Portal.Dev;

/// <summary>Requests about labels.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="agents">The agents.</param>
/// <param name="limits">The engine limits.</param>
/// <param name="adviser">Words the question for suggestions and reads the answer.</param>
/// <param name="asks">Asks the engine's runner.</param>
internal sealed class LabelHandlers(IStore store, IGuard guard, IAccess access, IAgents agents, IEngineLimits limits, ILabelAdviser adviser, IRunnerAsks asks) : IHandlers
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
        (string runnerId, RunnerQuery question) = await store.Run(() => Question(request, caller), cancellation);
        ReportAnswer answer = await asks.Ask(runnerId, question, patience, cancellation: cancellation);

        LabelAdvice? advice = AnswerShape.Read<LabelAdvice>(answer.Text);
        LabelSuggestions suggestions = await store.Run(
            () =>
            {
                SuiteState suite = guard.Suite(request.SuiteId, caller);
                Require(suite, caller, Level(suite, request.ProductId));
                if (store.Global.Engines.Find(question.EngineId) is { } engine)
                {
                    limits.Record(engine, answer.Tokens, answer.Usage);
                    limits.Came(engine, question.Model, answer.Model);
                }

                return new LabelSuggestions { Items = advice is null ? [] : adviser.Read(suite, Level(suite, request.ProductId), advice) };
            },
            cancellation);

        // Refused only now, so that what the question used is still counted.
        return answer.Problem is { } problem ? throw new DevException(problem)
            : advice is null ? throw new DevException("The runner has another version. Ask again once it is updated.")
            : suggestions;
    }

    // The suite's own work, so it needs no permission to use an agent.
    private (string RunnerId, RunnerQuery Question) Question(SuggestLabels request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        ProductData? product = Require(suite, caller, Level(suite, request.ProductId));
        guard.Active(suite);
        AgentUse use = new() { Product = product, IsAside = true };
        IReadOnlyList<IReadOnlyList<string>> usual = agents.For(suite, DefaultUse.LabelSuggestions, product);
        if (usual.Count == 0)
        {
            throw new DevException("Set up an agent to have labels suggested.");
        }

        Assignment choice = agents.Choose(suite, DefaultUse.LabelSuggestions, use)
            ?? throw new DevException(agents.Why(suite, usual[0][0], use));
        EngineData engine = choice.Leaf.Engine;
        IEnumerable<ChangeData> changes = suite.Changes.Peek()
            .Where(change => change.State != ChangeState.Report && (product is null || change.ProductId == product.Id) && access.Has(suite.Data, caller.Id, PermissionKeys.SeeChanges, suite.Products.Find(change.ProductId)))
            .OrderByDescending(change => change.Updated);
        return (engine.ComputerId!, new()
        {
            Id = Ids.New(),
            Kind = RunnerQueryKind.Ask,
            Place = store.Global.Runners.Find(engine.ComputerId!)?.Name ?? "The runner",
            Provider = engine.Provider,
            EngineId = engine.Id,
            SignInId = engine.SignInId,
            Address = engine.Address,
            Server = engine.Server,
            IsOnePromptAtATime = engine.IsOnePromptAtATime,
            ContextTokens = engine.ContextTokens,
            Model = choice.Leaf.Model,
            Effort = choice.Leaf.Effort,
            Shape = AnswerShape.Of<LabelAdvice>(),
            Prompt = adviser.Ask(suite, product, changes),
            Instructions = adviser.Instructions,
        });
    }
}
