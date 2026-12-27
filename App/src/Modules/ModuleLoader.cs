namespace Markwardt.Portal;

/// <summary>
/// Loads modules and builds their web apps.
/// </summary>
internal interface IModuleLoader
{
    /// <summary>Loads the assembly of a module.</summary>
    Task<LoadedModule> Load(string id, string file, CancellationToken cancellation = default);

    /// <summary>Builds the web app of a loaded module, which the caller then starts.</summary>
    WebApplication Build(LoadedModule module, ModuleOptions options);
}

/// <inheritdoc />
internal sealed class ModuleLoader(IModuleFile files) : IModuleLoader
{
    /// <inheritdoc />
    public async Task<LoadedModule> Load(string id, string file, CancellationToken cancellation = default)
    {
        ModuleInfo info = files.Read(file);
        string folder = await files.Unpack(file, cancellation);
        string library = Path.Combine(folder, "lib");
        ModuleContext context = new(id, library);
        Assembly assembly = context.LoadFromAssemblyPath(Path.Combine(library, $"{info.AssemblyName}.dll"));
        Type[] found = [.. assembly.GetTypes().Where(type => type is { IsAbstract: false, IsClass: true } && typeof(IPortalModule).IsAssignableFrom(type))];
        return found.Length == 1
            ? new LoadedModule { Context = context, Assembly = assembly, Type = found[0], Files = Path.Combine(folder, "files"), Worker = Path.Combine(folder, "worker") }
            : throw new PortalException($"A module has exactly one class implementing {nameof(IPortalModule)}; this one has {found.Length}.");
    }

    /// <inheritdoc />
    public WebApplication Build(LoadedModule module, ModuleOptions options)
    {
        // Whatever looks an assembly up by name while this goes on finds the module's.
        using AssemblyLoadContext.ContextualReflectionScope scope = module.Context.EnterContextualReflection();
        IPortalModule instance = (IPortalModule)Activator.CreateInstance(module.Type, nonPublic: true)!;
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = module.Assembly.GetName().Name,
            ContentRootPath = module.Files,
            WebRootPath = Path.Combine(module.Files, "wwwroot"),
            EnvironmentName = Environments.Production,

            // The files never change, so watching them would only use up what the system has for watching.
            Args = ["--hostBuilder:reloadConfigOnChange=false"],
        });
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(options.Settings.Select(setting => KeyValuePair.Create($"Settings:{setting.Key}", (string?)setting.Value)));
        PortalEnvironment environment = new() { AppId = module.Context.Id, AppName = options.Name, DataFolder = options.DataFolder, IsHosted = true };
        return PortalSetup.Build(instance, builder, environment, _ => options.Portal, services =>
        {
            // Added last, so that nothing the module does gives it a server or a lifetime of its own.
            services.AddSingleton(options.Server);
            services.AddSingleton<IHostLifetime, ModuleLifetime>();
            if (options.Log is { } log)
            {
                services.AddSingleton(log);
            }
        });
    }
}
