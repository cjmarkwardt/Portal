namespace Markwardt.Portal.Dev;

/// <summary>Requests about the viewer and the computer.</summary>
/// <param name="store">The state.</param>
/// <param name="access">The permissions.</param>
/// <param name="worker">The worker.</param>
/// <param name="versions">When what changed.</param>
/// <param name="watches">What pages show.</param>
internal sealed class DevHandlers(IStore store, IAccess access, IWorkerClient worker, IVersions versions, IWatches watches) : IHandlers
{
    // The renderer wants a flowchart's header on a line of its own, without the semicolon Mermaid allows.
    private readonly Regex flowHeader = new(@"\A(\s*(?:graph|flowchart)(?:[ \t]+[A-Za-z]{2})?)[ \t]*;");

    private readonly TimeSpan wait = TimeSpan.FromSeconds(25);

    // More than any page shows at once.
    private readonly int watchLimit = 50;

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<GetSession, Session>(Session);
        rpc.Add<WaitChanges, WaitResult>(Wait);
        rpc.Add<GetHostProblem, TextResult>(async (_, caller, cancellation) => caller.Require().Can("create-suites")
            ? await worker.Send(new CheckHost(), cancellation)
            : throw DevException.Forbidden());
        rpc.Add<DrawDiagram, TextResult>((request, _, _) => Task.FromResult(Draw(request.Source)));
    }

    private async Task<WaitResult> Wait(WaitChanges request, Caller caller, CancellationToken cancellation = default)
    {
        if (request.Watched.Count > watchLimit)
        {
            throw new DevException("That is more than can be watched at once.");
        }

        IReadOnlyList<Watched> watched = request.Watched.Count > 0 ? request.Watched : [new()];
        List<IReadOnlyCollection<string>> groups = await store.Run(() => watched.Select(one => watches.Of(one, caller)).ToList(), cancellation);
        (long version, IReadOnlyList<int> changed) = await versions.Wait(request.After, groups, wait, cancellation);
        return new() { Version = version, Changed = changed };
    }

    private Session Session(GetSession request, Caller caller)
    {
        PortalUser? user = caller.User;
        return new()
        {
            User = user is null ? null : new()
            {
                Id = user.Id,
                Name = user.Name.Length > 0 ? user.Name : "Unnamed User",
                IsVerified = user.IsVerified,
                IsPortalAdmin = user.IsAdmin,
            },
            CanCreateSuites = user?.Can("create-suites") == true,
            Assumed = Assumed(caller),
        };
    }

    private AssumedRole? Assumed(Caller caller)
        => caller.Assumption is { } taken && store.Suite(taken.SuiteId) is { } suite && access.Assumed(suite.Data, caller.Id) is { } role
            ? new() { SuiteId = suite.Id, SuiteName = suite.Data.Name, Role = role, Lower = access.Lower(suite.Data, caller.Id) }
            : null;

    // Choosing where suites and backups go is what lets someone see the computer's folders.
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
}
