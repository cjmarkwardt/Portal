namespace Markwardt.Portal.Dev;

/// <summary>Requests about actions, secrets and runs.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="editor">The tables.</param>
/// <param name="lines">What permissions must not break.</param>
/// <param name="actions">The runs.</param>
/// <param name="people">The users.</param>
internal sealed class ActionHandlers(IStore store, IGuard guard, IAccess access, ITableEditor editor, ILineRules lines, IActions actions, IPeople people) : IHandlers
{
    private readonly Regex variable = new(@"^[A-Za-z_][A-Za-z0-9_]{0,99}\z");

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<SaveAction, IdResult>(Save);
        rpc.Do<RemoveAction>(Remove);
        rpc.Do<SaveSecret>(SaveSecret);
        rpc.Do<RemoveSecret>((request, caller) =>
        {
            (SuiteState _, ProductData product) = Managed(request.ProductId, caller);
            if (product.Secrets.RemoveAll(secret => secret.Id == request.SecretId) == 0)
            {
                throw DevException.Missing("The secret");
            }
        });
        rpc.Run<RunAction, IdResult>(Run);
        rpc.Run<GetRun, RunInfo>((request, caller) =>
        {
            foreach (SuiteState suite in store.Suites)
            {
                if (suite.Runs.Find(request.RunId) is { } run && actions.MaySee(suite, run, caller.Id))
                {
                    return Info(suite, run, caller);
                }
            }

            throw DevException.Missing("The run");
        });
        rpc.Run<ListRuns, RunList>((request, caller) =>
        {
            (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
            return new()
            {
                Runs = [.. suite.Runs.Where(run => run.ProductId == product.Id && actions.MaySee(suite, run, caller.Id))
                    .OrderByDescending(run => run.Time).Select(run => Info(suite, run, caller))],
            };
        });
    }

    private ProductRef Managed(string productId, Caller caller)
    {
        ProductRef item = guard.Product(productId, caller);
        guard.Require(item.Suite, caller, PermissionKeys.ManageActions, item.Product);
        guard.Active(item.Suite, item.Product);
        return item;
    }

    private RunInfo Info(SuiteState suite, RunData run, Caller caller)
        => new()
        {
            Id = run.Id,
            ProductId = run.ProductId,
            ActionId = run.ActionId,
            ActionName = run.ActionName,
            User = people.Person(run.UserId),
            Target = run.Target,
            IsRemote = run.IsRemote,
            Time = run.Time,
            State = run.State,
            Output = run.Output,
            Files = [.. run.Files.Select(file => new RunFile { Name = file.Name, Size = file.Size, Url = $"{caller.AppUrl.TrimEnd('/')}/api/runs/{run.Id}/files/{Uri.EscapeDataString(file.Name)}" })],
        };

    private IdResult Save(SaveAction request, Caller caller)
    {
        ActionInfo info = request.Action;
        (SuiteState suite, ProductData product) = Managed(info.ProductId, caller);
        string userId = caller.Require().Id;
        string name = info.Name.Trim();
        ActionData? action = product.Actions.FirstOrDefault(item => item.Id == info.Id);
        if (info.Id.Length > 0 && action is null)
        {
            throw DevException.Missing("The action");
        }

        if (name.Length is 0 or > 60 || product.Actions.Any(other => other != action && other.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new DevException("An action needs a name of its own, of up to 60 characters.");
        }

        if (!Paths.IsSafe(info.Script) || !info.Script.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            throw new DevException("A script is a .cs file of the product.");
        }

        if (info.Kind != ActionKind.Custom && product.Actions.Any(other => other != action && other.Kind == info.Kind))
        {
            throw new DevException($"A product has one {info.Kind} action.");
        }

        bool isNew = action is null;
        action ??= new() { Id = Ids.New() };
        action.Name = name;
        action.Script = info.Script;
        action.Kind = info.Kind;

        // The special actions prepare and build on the server.
        action.IsRemote = info.Kind != ActionKind.Custom || info.IsRemote;
        if (isNew)
        {
            product.Actions.Add(action);
        }

        string key = PermissionKeys.Action + action.Id;
        if (action.Kind != ActionKind.Custom)
        {
            foreach (string cell in product.Cells.Keys.Where(cell => cell.EndsWith("|" + key, StringComparison.Ordinal)).ToList())
            {
                product.Cells.Remove(cell);
            }

            return new() { Id = action.Id };
        }

        IReadOnlyList<string> ladder = access.Ladder(suite.Data);
        if (isNew)
        {
            // A new action is ticked for owners and those who manage actions, then for whoever is named.
            string? manager = ladder.Skip(2).FirstOrDefault(column => column != Roles.Owner && access.Granted(suite.Data, product, column, PermissionKeys.ManageActions));
            if (manager is not null)
            {
                foreach (string column in ladder.Skip(access.Rank(suite.Data, manager)).Where(column => column != Roles.Owner))
                {
                    product.Cells[Roles.Cell(column, key)] = CellState.Enabled;
                }
            }
        }

        Allow(suite, product, userId, key, info.RoleIds, isNew);
        lines.Check(suite);
        return new() { Id = action.Id };
    }

    // Brings an action's row to the roles named, by the same edits and limits as in the table.
    private void Allow(SuiteState suite, ProductData product, string userId, string key, IReadOnlyList<string> wanted, bool isNew)
    {
        SuiteData data = suite.Data;
        List<string> ladder = [.. access.Ladder(data).Where(column => column != Roles.Owner)];
        bool Granted(string column)
            => access.Granted(data, product, column, key);
        void Set(string column, CellState state)
            => editor.SetProduct(suite, product, userId, column, key, state);

        string? lowest = ladder.Skip(2).FirstOrDefault(wanted.Contains);
        int from = lowest is null ? ladder.Count : ladder.IndexOf(lowest);

        // Naming roles for a new action only adds to those who manage actions.
        if (!isNew && from > 2 && ladder.Take(from).LastOrDefault(Granted) is not null)
        {
            Set(ladder[from - 1], CellState.Disabled);
        }

        if (lowest is not null && !Granted(lowest))
        {
            Set(lowest, CellState.Enabled);
        }

        foreach (string side in data.Roles.Where(role => role.IsSide && (role.ProductId is null || role.ProductId == product.Id)).Select(role => role.Id))
        {
            if (wanted.Contains(side) && !Granted(side))
            {
                Set(side, CellState.Enabled);
            }
            else if (!isNew && !wanted.Contains(side) && product.Cells.ContainsKey(Roles.Cell(side, key)))
            {
                Set(side, CellState.Inherit);
            }
        }
    }

    private void Remove(RemoveAction request, Caller caller)
    {
        (SuiteState _, ProductData product) = Managed(request.ProductId, caller);
        ActionData action = product.Actions.FirstOrDefault(item => item.Id == request.ActionId) ?? throw DevException.Missing("The action");
        product.Actions.Remove(action);
        product.Secrets.ForEach(secret => secret.ActionIds.Remove(action.Id));
        foreach (string cell in product.Cells.Keys.Where(cell => cell.EndsWith("|" + PermissionKeys.Action + action.Id, StringComparison.Ordinal)).ToList())
        {
            product.Cells.Remove(cell);
        }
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

        secret.ActionIds = [.. request.ActionIds.Where(id => product.Actions.Any(action => action.Id == id && action.IsRemote && action.Kind != ActionKind.Setup))];
    }

    private IdResult Run(RunAction request, Caller caller)
    {
        foreach (SuiteState suite in store.Suites)
        {
            foreach (ProductData product in suite.Products.Where(product => access.Sees(suite.Data, caller.Id, product)))
            {
                if (product.Actions.FirstOrDefault(item => item.Id == request.ActionId) is not { } action)
                {
                    continue;
                }

                string userId = caller.Require().Id;
                if (!actions.MayRun(suite, product, action, userId))
                {
                    throw DevException.Forbidden("You may not run that action.");
                }

                return new() { Id = actions.Run(suite, action, product, userId, request).Id };
            }
        }

        throw DevException.Missing("The action");
    }
}
