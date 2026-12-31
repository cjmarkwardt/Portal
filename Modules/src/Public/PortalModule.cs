namespace Markwardt.Portal.Modules;

/// <summary>
/// A module of the portal. Its assembly has exactly one class implementing this, with a constructor without parameters.
/// </summary>
/// <remarks>
/// A module lives in the portal's one web app and service container, keyed by the identifier in its manifest where the
/// portal has to tell modules apart. It takes its <see cref="IPortal" /> with <c>[FromKeyedServices(id)]</c>. It
/// registers its <see cref="IPortalModuleHooks" /> as a keyed singleton, and each piece of background work as a keyed
/// transient <c>IHostedService</c>: a new one is started whenever the module is, and stopped when it is disabled.
/// </remarks>
public interface IPortalModule
{
    /// <summary>Gets what the portal is told about the module.</summary>
    PortalManifest Manifest { get; }

    /// <summary>Adds the module's services, whether or not it is enabled.</summary>
    /// <param name="services">The portal's container, which already holds the portal's own services.</param>
    void Add(IServiceCollection services)
    {
    }

    /// <summary>
    /// Maps the module's endpoints, which only answer at the module's own address and only while it is enabled. The
    /// portal has decided who gets through before a request reaches one, and says who it is in <c>HttpContext.PortalUser</c>.
    /// </summary>
    /// <param name="endpoints">Where to map them.</param>
    void Map(IEndpointRouteBuilder endpoints);
}
