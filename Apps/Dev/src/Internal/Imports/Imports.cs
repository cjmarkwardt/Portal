namespace Markwardt.Portal.Dev;

/// <summary>
/// The products being imported. Where they come from is only held in memory, so a restart ends them.
/// </summary>
internal interface IImports
{
    /// <summary>Starts an import once it is saved; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="import">The product being imported.</param>
    /// <param name="source">Where its files come from.</param>
    void Start(SuiteState suite, ImportData import, ImportSource source);

    /// <summary>Stops an import and forgets the product; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="import">The product being imported.</param>
    /// <param name="userId">Who stops it.</param>
    void Cancel(SuiteState suite, ImportData import, string? userId);

    /// <summary>Fails the imports that nothing is carrying out any more, as after a restart.</summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once they are gone.</returns>
    Task Recover(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="worker">The worker.</param>
/// <param name="outbox">The requests to the worker.</param>
/// <param name="factory">Makes the product.</param>
/// <param name="notifier">The notifications.</param>
/// <param name="unfinished">Removes a suite left without its product.</param>
/// <param name="lifetime">Says when the portal stops.</param>
/// <param name="logger">The log.</param>
internal sealed class Imports(IStore store, IWorkerClient worker, IOutbox outbox, IProductFactory factory, INotifier notifier, IUnfinishedSuites unfinished, IHostApplicationLifetime lifetime, ILogger<Imports> logger) : IImports
{
    private readonly ConcurrentDictionary<string, CancellationTokenSource> running = new();

    /// <inheritdoc />
    public void Start(SuiteState suite, ImportData import, ImportSource source)
    {
        CancellationTokenSource stopped = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping);
        running[import.Id] = stopped;
        suite.Imports.Add(import);
        ImportRepository request = new()
        {
            Suite = suite.Ref,
            ProductId = import.Id,
            LineId = import.Product.LineId,
            Url = source.Url.Trim(),
            Branch = source.Branch.Trim(),
            UserName = source.UserName.Trim(),
            Token = source.Token.Trim(),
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
        suite.Imports.Remove(import.Id);
        string url = Discard(suite, import.Id, true);

        if (import.UserId != userId)
        {
            notifier.Notify([import.UserId], $"{import.Product.Name}: the import was cancelled", suite.Data.Name, url);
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
    public Task Recover(CancellationToken cancellation = default)
        => store.Run(
            () =>
            {
                foreach (SuiteState suite in store.Suites.ToList())
                {
                    foreach (ImportData import in suite.Imports.Where(import => !running.ContainsKey(import.Id)).ToList())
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
            Discard(suite, request.ProductId, false);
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
        string text = result.Submodules.Count == 0 ? suite.Data.Name : $"Submodules left out: {(left.Length > 500 ? left[..500] + "..." : left)}";
        notifier.Notify([import.UserId], $"{import.Product.Name}: imported", text, $"products/{import.Id}");
    }

    private void Fail(SuiteState suite, ImportData import, string problem)
    {
        suite.Imports.Remove(import.Id);
        string url = Discard(suite, import.Id, false);
        notifier.Notify([import.UserId], $"{import.Product.Name}: the import failed", problem, url);
    }

    // Whatever the worker made of it goes, once it has stopped, and with it a suite that was only for it. Gives where
    // to look now.
    private string Discard(SuiteState suite, string productId, bool isRunning)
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

        outbox.Add(new DeleteRepository { Suite = suite.Ref, ProductId = productId });
        return $"suites/{suite.Id}";
    }
}
