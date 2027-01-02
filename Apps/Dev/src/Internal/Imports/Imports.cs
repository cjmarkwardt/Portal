namespace Markwardt.Portal.Dev;

/// <summary>
/// The products being imported. The access token is only held in memory, so a restart ends the imports under way. One
/// that failed stays until it is tried again or deleted.
/// </summary>
internal interface IImports
{
    /// <summary>Starts an import once it is saved; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="import">The product being imported.</param>
    /// <param name="source">Where its files come from.</param>
    void Start(SuiteState suite, ImportData import, ImportSource source);

    /// <summary>Stops an import, or deletes one that failed, and forgets the product; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="import">The product being imported.</param>
    /// <param name="userId">Who stops it.</param>
    void Cancel(SuiteState suite, ImportData import, string? userId);

    /// <summary>Tries a failed import again, as a new one in its place; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="import">The import that failed.</param>
    /// <param name="source">Where its files come from now.</param>
    /// <param name="userId">Who tries again.</param>
    /// <exception cref="DevException">It is still under way.</exception>
    void Retry(SuiteState suite, ImportData import, ImportSource source, string userId);

    /// <summary>Ends the imports under way, which may be tried again; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="reason">Why, as shown.</param>
    void Interrupt(string reason);

    /// <summary>Fails the imports that nothing is carrying out any more, as after a restart.</summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once they have.</returns>
    Task Recover(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="worker">The worker.</param>
/// <param name="outbox">The requests to the worker.</param>
/// <param name="factory">Makes the product.</param>
/// <param name="notifier">The notifications.</param>
/// <param name="unfinished">Removes a suite left with neither a product nor an import.</param>
/// <param name="portal">Says when the module stops.</param>
/// <param name="logger">The log.</param>
internal sealed class Imports(IStore store, IWorkerClient worker, IOutbox outbox, IProductFactory factory, INotifier notifier, IUnfinishedSuites unfinished, [FromKeyedServices(DevModule.Key)] IPortal portal, ILogger<Imports> logger) : IImports
{
    private readonly ConcurrentDictionary<string, CancellationTokenSource> running = new();

    /// <inheritdoc />
    public void Start(SuiteState suite, ImportData import, ImportSource source)
    {
        CancellationTokenSource stopped = CancellationTokenSource.CreateLinkedTokenSource(portal.Stopping);
        running[import.Id] = stopped;
        import.Url = source.Url.Trim();
        import.Branch = source.Branch.Trim();
        import.UserName = source.UserName.Trim();
        import.FetchedId ??= Ids.New();
        suite.Imports.Add(import);
        ImportRepository request = new()
        {
            Suite = suite.Ref,
            ProductId = import.Id,
            LineId = import.Product.LineId,
            Url = import.Url,
            Branch = import.Branch,
            UserName = import.UserName,
            Token = source.Token.Trim(),
            FetchedId = import.FetchedId,
        };

        store.Defer(saved =>
        {
            // The request that asked for it does not wait, as this takes as long as it takes.
            _ = Task.Run(() => Carry(request, stopped.Token), CancellationToken.None);
            return Task.CompletedTask;
        });
    }

    /// <inheritdoc />
    public void Cancel(SuiteState suite, ImportData import, string? userId)
    {
        bool isRunning = import.Problem is null;
        suite.Imports.Remove(import.Id);
        string url = Discard(suite, import.Id, import.FetchedId, isRunning);

        if (import.UserId == userId)
        {
            notifier.Withdraw($"import:{import.Id}");
        }
        else
        {
            Tell(suite, import, isRunning ? "The import was cancelled" : "The failed import was deleted", url);
        }

        store.Defer(async _ =>
        {
            if (running.TryRemove(import.Id, out CancellationTokenSource? stopped))
            {
                await stopped.CancelAsync();
            }
        });
    }

    /// <inheritdoc />
    public void Retry(SuiteState suite, ImportData import, ImportSource source, string userId)
    {
        if (import.Problem is null)
        {
            throw new DevException("It is being imported already.");
        }

        // Under new identifiers, so that nothing left of the failed one, here or in the worker, gets in its way.
        // Only the large files it fetched are gone on from, which are those of its address and no other's.
        string productId = Ids.New();
        bool isSame = import.Url == source.Url.Trim();
        suite.Imports.Remove(import.Id);
        if (!isSame && import.FetchedId is not null)
        {
            outbox.Add(new DeleteRepository { Suite = suite.Ref, ProductId = import.Id, FetchedId = import.FetchedId });
        }

        Start(suite, new() { Id = productId, Product = import.Product with { Id = productId, LineId = Ids.New() }, UserId = userId, FetchedId = isSame ? import.FetchedId : null }, source);
    }

    /// <inheritdoc />
    public void Interrupt(string reason)
    {
        foreach (SuiteState suite in store.Suites.ToList())
        {
            foreach (ImportData import in suite.Imports.Where(import => import.Problem is null).ToList())
            {
                if (running.TryRemove(import.Id, out CancellationTokenSource? stopped))
                {
                    stopped.Cancel();
                }

                Fail(suite, import, reason);
            }
        }
    }

    /// <inheritdoc />
    public Task Recover(CancellationToken cancellation = default)
        => store.Run(
            () =>
            {
                foreach (SuiteState suite in store.Suites.ToList())
                {
                    foreach (ImportData import in suite.Imports.Where(import => import.Problem is null && !running.ContainsKey(import.Id)).ToList())
                    {
                        Fail(suite, import, "The portal restarted while it was imported.");
                    }
                }

                unfinished.Sweep();
            },
            cancellation);

    private async Task Carry(ImportRepository request, CancellationToken cancellation)
    {
        try
        {
            ImportResult? result = null;
            string problem = "The import failed.";

            try
            {
                result = await worker.Send(request, cancellation);
            }
            catch (Exception) when (cancellation.IsCancellationRequested)
            {
                return;
            }
            catch (DevException exception)
            {
                problem = exception.Message;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Importing a product failed.");
            }

            await store.Run(() => Finish(request, result, problem), CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Finishing an import failed.");
        }
        finally
        {
            running.TryRemove(request.ProductId, out _);
        }
    }

    private void Finish(ImportRepository request, ImportResult? result, string problem)
    {
        if (store.Suite(request.Suite.Id) is not { } suite)
        {
            return;
        }

        if (suite.Imports.Find(request.ProductId) is not { } import)
        {
            // It was cancelled while the worker was finishing it.
            Discard(suite, request.ProductId, request.FetchedId, false);
            return;
        }

        if (result is null)
        {
            Fail(suite, import, problem);
            return;
        }

        suite.Imports.Remove(import.Id);
        factory.Create(suite, import.Product);
        string left = string.Join(", ", result.Submodules);
        string text = result.Submodules.Count == 0 ? "Imported" : $"Imported. Submodules left out: {left}";
        Tell(suite, import, text, $"_/products/{import.Id}");
    }

    private void Fail(SuiteState suite, ImportData import, string problem)
    {
        import.Problem = problem;
        outbox.Add(new DeleteRepository { Suite = suite.Ref, ProductId = import.Id });
        Tell(suite, import, $"The import failed. {problem}", $"_/suites/{suite.Id}");
    }

    private void Tell(SuiteState suite, ImportData import, string text, string path)
        => notifier.Tell(suite, new() { Kind = NoticeKinds.Started, Thing = $"import:{import.Id}", Title = import.Product.Name, Text = text, Path = path }, [import.UserId]);

    // Whatever the worker made of it goes, once it has stopped, and with it a suite that was only for it. Gives where
    // to look now.
    private string Discard(SuiteState suite, string productId, string? fetchedId, bool isRunning)
    {
        if (isRunning)
        {
            outbox.Add(new CancelImport { ProductId = productId });
        }

        if (suite.Data.IsSingle && !suite.Products.Any() && !suite.Imports.Any())
        {
            unfinished.Discard(suite);
            return "./";
        }

        outbox.Add(new DeleteRepository { Suite = suite.Ref, ProductId = productId, FetchedId = fetchedId });
        return $"_/suites/{suite.Id}";
    }
}
