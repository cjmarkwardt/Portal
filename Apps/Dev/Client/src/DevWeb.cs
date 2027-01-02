namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Dev's part of the portal's web app, shown at Dev's address.
/// </summary>
public static class DevWeb
{
    /// <summary>Gets the identifier of the module.</summary>
    public static string Module { get; } = "dev";

    /// <summary>Gets the frame around Dev's pages.</summary>
    public static Type Layout { get; } = typeof(Frame);

    /// <summary>Gets the page shown where there is none.</summary>
    public static Type NotFound { get; } = typeof(Pages.NotFound);

    extension(IServiceCollection services)
    {
        /// <summary>Adds what Dev's pages use.</summary>
        /// <param name="http">The client that reaches the portal, which is made ready for Dev too.</param>
        /// <returns>The services.</returns>
        public IServiceCollection AddDevClient(HttpClient http)
        {
            http.Timeout = TimeSpan.FromMinutes(10);

            // Dev takes a request only with this header, which no other site can send it.
            http.DefaultRequestHeaders.Add(DevRoutes.Header, "1");
            services.AddSingleton(TimeProvider.System);
            services.AddScoped<IClock, Clock>();
            services.AddScoped<IDevApi, DevApi>();
            services.AddScoped<IDevState, DevState>();
            services.AddScoped<IAddressBook, AddressBook>();
            services.AddScoped<IPlaces, Places>();
            services.AddScoped<IViewChoices, ViewChoices>();
            services.AddScoped<IWordWrap, WordWrap>();
            services.AddScoped<IMarkdown, MarkdownRenderer>();
            services.AddScoped<IHighlighter, Highlighter>();
            services.AddScoped<IDevScripts, DevScripts>();
            services.AddScoped<IDiagrams, Diagrams>();
            services.AddScoped<ILocalRunner, LocalRunner>();
            services.AddScoped<ILocalFiles, LocalFiles>();
            return services;
        }
    }
}
