namespace Markwardt.Portal;

/// <summary>
/// Builds the web apps of modules.
/// </summary>
internal interface IModuleLoader
{
    /// <summary>Builds the web app of a module, which the caller then starts.</summary>
    WebApplication Build(LoadedModule module, ModuleOptions options);
}

/// <inheritdoc />
internal sealed class ModuleLoader : IModuleLoader
{
    /// <inheritdoc />
    public WebApplication Build(LoadedModule module, ModuleOptions options)
    {
        IPortalModule instance = (IPortalModule)Activator.CreateInstance(module.Module.Type, nonPublic: true)!;
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = module.Module.Assembly.GetName().Name,
            ContentRootPath = module.Files,
            WebRootPath = Path.Combine(module.Files, "wwwroot"),
            EnvironmentName = Environments.Production,

            // The files never change, so watching them would only use up what the system has for watching.
            Args = ["--hostBuilder:reloadConfigOnChange=false"],
        });
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(options.Settings.Select(setting => KeyValuePair.Create($"Settings:{setting.Key}", (string?)setting.Value)));
        PortalEnvironment environment = new() { AppId = module.Module.Id, AppName = options.Name, DataFolder = options.DataFolder, IsHosted = true };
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
