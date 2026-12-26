namespace Markwardt.Portal.Modules;

/// <summary>
/// A web app the portal runs inside itself. A module's assembly has exactly one class implementing this, with a constructor without parameters.
/// </summary>
public interface IPortalModule
{
    /// <summary>
    /// Adds the module's own services. The portal's are already there.
    /// </summary>
    /// <param name="builder">The builder of the module's web app.</param>
    void Add(WebApplicationBuilder builder)
    {
    }

    /// <summary>
    /// Adds the module's middleware and endpoints. Who is signed in is already known to what is added here.
    /// </summary>
    /// <param name="app">The module's web app.</param>
    void Use(WebApplication app);
}

/// <summary>
/// Runs a module by itself, outside the portal.
/// </summary>
public static class PortalModule
{
    /// <summary>
    /// Runs a module as an ordinary web app. In the Development environment a stand-in user is signed in and mail is only logged.
    /// </summary>
    /// <typeparam name="TModule">The module.</typeparam>
    /// <param name="args">The arguments of the program.</param>
    /// <param name="cancellation">Stops the app.</param>
    /// <returns>A task that completes when the app has stopped.</returns>
    public static async Task Run<TModule>(string[] args, CancellationToken cancellation = default)
        where TModule : IPortalModule, new()
    {
        await using WebApplication app = Build(new TModule(), WebApplication.CreateBuilder(args));
        await app.RunAsync(cancellation);
    }

    internal static WebApplication Build(IPortalModule module, WebApplicationBuilder builder)
    {
        PortalEnvironment environment = PortalEnvironment.Read(builder.Configuration, builder.Environment);
        builder.Configuration.AddInMemoryCollection(environment.DefaultSettings(builder.Configuration));
        return PortalSetup.Build(module, builder, environment, services => new StandalonePortal(environment, services.GetRequiredService<ILogger<StandalonePortal>>()));
    }
}
