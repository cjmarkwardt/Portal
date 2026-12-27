namespace Markwardt.Portal;

/// <summary>
/// Loads modules and builds their web apps without starting them, in the process that <see cref="IModuleCheck" /> starts.
/// </summary>
internal interface IModuleChecker
{
    /// <summary>Tells which modules do not load.</summary>
    Task<IReadOnlyList<ModuleProblem>> Check(IReadOnlyList<ModuleToCheck> modules, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class ModuleChecker(IModuleLoader loader) : IModuleChecker
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<ModuleProblem>> Check(IReadOnlyList<ModuleToCheck> modules, CancellationToken cancellation = default)
    {
        List<ModuleProblem> problems = [];
        foreach (ModuleToCheck module in modules)
        {
            // An empty data folder: what is running keeps the real one, and nothing may be changed in it yet.
            DirectoryInfo data = Directory.CreateTempSubdirectory("portal-check-");
            try
            {
                LoadedModule loaded = await loader.Load(module.Id, module.File, cancellation);
                string manifest = Path.Combine(loaded.Files, PortalProtocol.ManifestFile);
                PortalEnvironment environment = new()
                {
                    AppId = module.Id,
                    AppName = module.Id,
                    DataFolder = data.FullName,
                    IsHosted = true,

                    // Nothing listens there, but a module with a worker expects to be told where.
                    WorkerSocket = File.Exists(manifest) && PortalManifest.Parse(await File.ReadAllTextAsync(manifest, cancellation)).Worker is not null
                        ? Path.Combine(data.FullName, "worker.sock")
                        : null,
                };
                await using WebApplication app = loader.Build(loaded, new ModuleOptions
                {
                    Name = module.Id,
                    DataFolder = data.FullName,
                    Settings = module.Settings,
                    Portal = new StandalonePortal(environment, NullLogger<StandalonePortal>.Instance),
                    Server = new ModuleServer(),
                });

                // Endpoints are otherwise only worked out when the first request arrives.
                using AssemblyLoadContext.ContextualReflectionScope scope = loaded.Context.EnterContextualReflection();
                _ = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).Count();
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                Exception cause = exception is TargetInvocationException { InnerException: { } inner } ? inner : exception;
                problems.Add(new ModuleProblem { Id = module.Id, Error = cause.Message.Split('\n')[0] });
            }
            finally
            {
                data.Delete(true);
            }
        }

        return problems;
    }
}
