namespace Markwardt.Portal;

/// <summary>
/// Loads modules and builds their web apps without starting them, in the process that <see cref="IModuleCheck" /> starts.
/// </summary>
internal interface IModuleChecker
{
    /// <summary>Tells which modules do not load. One this portal does not come with is left out.</summary>
    Task<IReadOnlyList<ModuleProblem>> Check(IReadOnlyList<ModuleToCheck> modules, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class ModuleChecker(IModuleCatalog catalog, IModuleFiles files, IModuleLoader loader) : IModuleChecker
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<ModuleProblem>> Check(IReadOnlyList<ModuleToCheck> modules, CancellationToken cancellation = default)
    {
        List<ModuleProblem> problems = [];
        foreach (ModuleToCheck module in modules)
        {
            if (catalog.Find(module.Id) is not { } built)
            {
                continue;
            }

            // Folders of their own: what is running keeps the real ones, and nothing may be changed in them yet.
            DirectoryInfo scratch = Directory.CreateTempSubdirectory("portal-check-");
            try
            {
                string data = Directory.CreateDirectory(Path.Combine(scratch.FullName, "data")).FullName;
                LoadedModule loaded = await files.Extract(built, scratch.FullName, cancellation);
                PortalEnvironment environment = new()
                {
                    AppId = module.Id,
                    AppName = built.Manifest.Name,
                    DataFolder = data,
                    IsHosted = true,

                    // Nothing listens there, but a module with a worker expects to be told where.
                    WorkerSocket = built.Manifest.Worker is null ? null : Path.Combine(data, "worker.sock"),
                };
                await using WebApplication app = loader.Build(loaded, new ModuleOptions
                {
                    Name = built.Manifest.Name,
                    DataFolder = data,
                    Settings = module.Settings,
                    Portal = new StandalonePortal(environment),
                    Server = new ModuleServer(),
                });

                // Endpoints are otherwise only worked out when the first request arrives.
                _ = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).Count();
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                Exception cause = exception is TargetInvocationException { InnerException: { } inner } ? inner : exception;
                problems.Add(new ModuleProblem { Id = module.Id, Error = cause.Message.Split('\n')[0] });
            }
            finally
            {
                scratch.Delete(true);
            }
        }

        return problems;
    }
}
