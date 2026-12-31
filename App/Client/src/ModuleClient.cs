namespace Markwardt.Portal.Client;

/// <summary>
/// What a module has of its own in the web app, which is shown at its address.
/// </summary>
internal sealed record ModuleClient
{
    /// <summary>Gets the assembly that holds the module's pages.</summary>
    public required System.Reflection.Assembly Pages { get; init; }

    /// <summary>Gets the frame around them.</summary>
    public required Type Layout { get; init; }

    /// <summary>Gets the page shown where there is none.</summary>
    public required Type NotFound { get; init; }

    /// <summary>Gets what adds the services of the pages, given the client they reach the portal with.</summary>
    public required Action<IServiceCollection, HttpClient> Add { get; init; }

    /// <summary>Finds what a module has in the web app.</summary>
    /// <param name="module">The module, or <see langword="null" /> for none.</param>
    /// <returns>What it has, or <see langword="null" /> for a module without pages here.</returns>
    public static ModuleClient? Of(string? module)
        => module == DevWeb.Module
            ? new() { Pages = typeof(DevWeb).Assembly, Layout = DevWeb.Layout, NotFound = DevWeb.NotFound, Add = (services, http) => services.AddDevClient(http) }
            : null;
}
