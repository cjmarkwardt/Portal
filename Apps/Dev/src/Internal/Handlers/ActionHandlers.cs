namespace Markwardt.Portal.Dev;

/// <summary>Requests about actions, secrets and runs.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="actions">The runs.</param>
/// <param name="people">The users.</param>
/// <param name="worker">Reads what actions files define.</param>
internal sealed class ActionHandlers(IStore store, IGuard guard, IActions actions, IPeople people, IWorkerClient worker) : IHandlers
{
    private readonly Regex variable = new(@"^[A-Za-z_][A-Za-z0-9_]{0,99}\z");

    private readonly TimeSpan readLimit = TimeSpan.FromSeconds(30);

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Add<GetActions, ActionList>(List);
        rpc.Add<RunAction, RunStarted>(Run);
        rpc.Do<StopRun>((request, caller) =>
        {
            SuiteState suite = store.Suites.FirstOrDefault(suite => suite.Runs.Find(request.RunId) is not null) ?? throw DevException.Missing("The run");
            RunData run = suite.Runs.Find(request.RunId)!;
            if (!actions.MaySee(suite, run, caller.Id))
            {
                throw DevException.Missing("The run");
            }

            if (run.State is not (RunState.Waiting or RunState.Running))
            {
                throw new DevException("It has ended.");
            }

            if (!actions.MayStop(suite, run, caller.Id))
            {
                throw DevException.Forbidden("Only whoever started it or a manager may stop it.");
            }

            actions.Stop(suite, run, caller.Require().Id);
        });
        rpc.Do<SaveSecret>(SaveSecret);
        rpc.Do<RemoveSecret>((request, caller) =>
        {
            (SuiteState _, ProductData product) = Managed(request.ProductId, caller);
            if (product.Secrets.RemoveAll(secret => secret.Id == request.SecretId) == 0)
            {
                throw DevException.Missing("The secret");
            }
        });
        rpc.Run<GetRun, RunInfo>((request, caller) =>
        {
            foreach (SuiteState suite in store.Suites)
            {
                if (suite.Runs.Find(request.RunId) is { } run && actions.MaySee(suite, run, caller.Id))
                {
                    return Info(suite, run, caller);
                }
            }

            throw new DevException("That run is no longer kept: finished runs are forgotten after an hour.");
        });
    }

    private ProductRef Managed(string productId, Caller caller)
    {
        ProductRef item = guard.Product(productId, caller);
        guard.Require(item.Suite, caller, PermissionKeys.ManageSecrets, item.Product);
        guard.Active(item.Suite, item.Product);
        return item;
    }

    private RunInfo Info(SuiteState suite, RunData run, Caller caller)
        => new()
        {
            Id = run.Id,
            ProductId = run.ProductId,
            ActionName = run.ActionName,
            User = people.Person(run.UserId),
            Target = run.Target,
            IsRemote = run.IsRemote,
            Time = run.Time,
            State = run.State,
            Activity = run.Activity,
            Progress = run.Progress,
            Problem = run.Problem,
            Output = run.Output,
            PrintedAt = run.State is RunState.Waiting or RunState.Running ? run.PrintedAt : null,
            CanStop = actions.MayStop(suite, run, caller.Id),
            Files = [.. run.Files.Select(file => new RunFile { Name = file.Name, Size = file.Size, Url = $"{caller.AppUrl.TrimEnd('/')}/api/runs/{run.Id}/files/{Uri.EscapeDataString(file.Name)}" })],
        };

    private async Task<ActionList> List(GetActions request, Caller caller, CancellationToken cancellation = default)
    {
        (ReadActions? read, bool canRun, bool canRunOnServer) = await store.Run(
            () =>
            {
                (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
                guard.Require(suite, caller, PermissionKeys.SeeFiles, product);

                // A change nothing has worked on yet, or one that is done with, has no checkpoint to run on.
                if (request.ChangeId is not null && request.LineId is null && request.ReleaseId is null
                    && suite.Changes.Find(request.ChangeId) is { } change && change.ProductId == product.Id
                    && (!change.HasCopy || change.State is ChangeState.Merged or ChangeState.Released))
                {
                    return ((ReadActions?)null, false, false);
                }

                ActionTarget target = actions.Target(suite, product, request.LineId, request.ReleaseId, request.ChangeId);
                bool isActive = product.State == LifeState.Active && suite.Data.State == LifeState.Active && target.Line.State == LifeState.Active;
                return (new ReadActions { Suite = suite.Ref, Tree = target.Tree }, isActive && actions.MayRun(suite, product, caller.Id), isActive && actions.MayRun(suite, product, caller.Id, true));
            },
            cancellation);
        if (read is null)
        {
            return new();
        }

        ActionsFile file;
        try
        {
            file = await Read(read, cancellation);
        }
        catch (Exception exception) when (exception is DevException or OperationCanceledException && !cancellation.IsCancellationRequested)
        {
            return new() { Problem = "The actions could not be read just now." };
        }

        ActionInfo? Special(ActionKind kind, string? script)
            => script is null ? null : new() { Name = kind.ToString(), Script = script, Kind = kind, IsRemote = true };

        return new()
        {
            Actions = [.. new[] { Special(ActionKind.Setup, file.Setup), Special(ActionKind.Check, file.Check), Special(ActionKind.Publish, file.Publish) }.OfType<ActionInfo>(),
                .. file.Actions.Select(action => new ActionInfo { Name = action.Name, Script = action.Script, Kind = ActionKind.Custom, IsRemote = action.IsRemote })],
            Problem = file.Problem is { } wrong ? $"actions.json: {wrong}" : null,
            CanRun = canRun,
            CanRunOnServer = canRunOnServer,
        };
    }

    private async Task<ActionsFile> Read(ReadActions read, CancellationToken cancellation = default)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(readLimit);
        return await worker.Send(read, limit.Token);
    }

    private (SuiteState Suite, ProductData Product, string UserId) Runner(RunAction request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        string userId = caller.Require().Id;
        return actions.MayRun(suite, product, userId) ? (suite, product, userId) : throw DevException.Forbidden("Running actions needs seeing the files.");
    }

    private async Task<RunStarted> Run(RunAction request, Caller caller, CancellationToken cancellation = default)
    {
        ReadActions read = await store.Run(
            () =>
            {
                (SuiteState suite, ProductData product, _) = Runner(request, caller);
                return new ReadActions { Suite = suite.Ref, Tree = actions.Target(suite, product, request.LineId, request.ReleaseId, request.ChangeId).Tree };
            },
            cancellation);
        ActionsFile file = await Read(read, cancellation);
        if (file.Problem is { } wrong)
        {
            throw new DevException($"actions.json: {wrong}");
        }

        ActionEntry action = file.Actions.FirstOrDefault(item => item.Name.Equals(request.Name, StringComparison.OrdinalIgnoreCase)) ?? throw DevException.Missing("The action");

        // What may be done is asked again, since reading takes a while.
        return await store.Run(
            () =>
            {
                (SuiteState suite, ProductData product, string userId) = Runner(request, caller);
                if (!actions.MayRun(suite, product, userId, action.IsRemote))
                {
                    throw DevException.Forbidden("Running an action on the server takes the developer role.");
                }

                (RunData run, string? ticket) = actions.Run(suite, product, action, userId, request);
                return new RunStarted { Id = run.Id, Ticket = ticket };
            },
            cancellation);
    }

    private void SaveSecret(SaveSecret request, Caller caller)
    {
        (SuiteState _, ProductData product) = Managed(request.ProductId, caller);
        if (!variable.IsMatch(request.Name) || request.Name.StartsWith("DEV_", StringComparison.OrdinalIgnoreCase) || request.Value.Length > 100_000)
        {
            throw new DevException("A secret is named like an environment variable, not starting with DEV_.");
        }

        SecretData? secret = product.Secrets.FirstOrDefault(item => item.Name == request.Name);
        if (secret is null)
        {
            secret = new() { Id = Ids.New(), Name = request.Name };
            product.Secrets.Add(secret);
        }

        // An empty value keeps the saved one while the actions change.
        if (request.Value.Length > 0)
        {
            secret.Value = request.Value;
        }

        // Setup is given none: what it installs is kept and shared by later environments.
        secret.Actions = [.. request.Actions.Select(name => name.Trim()).Where(name => name.Length is > 0 and <= 60 && !name.Equals(nameof(ActionKind.Setup), StringComparison.OrdinalIgnoreCase)).Take(100)];
    }
}
