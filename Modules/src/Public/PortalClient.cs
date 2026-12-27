namespace Markwardt.Portal.Modules;

/// <summary>
/// Serves a Blazor WebAssembly web app as a module's interface.
/// </summary>
public static class PortalClientExtensions
{
    extension(WebApplication app)
    {
        /// <summary>
        /// Serves the web app in the web root: its files, compressed and revalidated by the browser on every use, and
        /// <c>index.html</c> for every page address nothing else answers. Every response gets a content security
        /// policy that allows only the module's own script and WebAssembly, unless it sets one itself. Call it in
        /// <see cref="IPortalModule.Use" />; endpoints mapped before or after it answer as usual.
        /// </summary>
        /// <param name="files">Where the files are, when not in the web root.</param>
        public void MapPortalClient(IFileProvider? files = null)
        {
            FileExtensionContentTypeProvider types = new();
            types.Mappings[".wasm"] = "application/wasm";
            types.Mappings[".dat"] = "application/octet-stream";
            types.Mappings[".blat"] = "application/octet-stream";
            types.Mappings[".webmanifest"] = "application/manifest+json";
            StaticFileOptions options = new()
            {
                FileProvider = files,
                ContentTypeProvider = types,
                ServeUnknownFileTypes = true,
                DefaultContentType = "application/octet-stream",
                // "private" keeps a proxy from replacing this: Cloudflare otherwise lets browsers keep scripts for hours.
                OnPrepareResponse = served => served.Context.Response.Headers.CacheControl = "private, no-cache",
            };

            app.Use((context, next) =>
            {
                context.Response.OnStarting(() =>
                {
                    IHeaderDictionary headers = context.Response.Headers;
                    if (headers.ContentSecurityPolicy.Count == 0)
                    {
                        headers.ContentSecurityPolicy = "default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; media-src 'self' blob:; object-src 'none'; base-uri 'self'; frame-ancestors 'none'";
                    }

                    headers.XContentTypeOptions = "nosniff";
                    headers["Referrer-Policy"] = "same-origin";
                    return Task.CompletedTask;
                });
                return next(context);
            });

            // Only the app's own files, which hold nothing secret, so compressing them over HTTPS gives nothing away.
            app.UseWhen(
                context => context.Request.Path.Value is { } path && (path.StartsWith("/_framework/", StringComparison.Ordinal) || path.StartsWith("/_content/", StringComparison.Ordinal)),
                branch => branch.UseResponseCompression());
            app.UseStaticFiles(options);

            // The fallback below leaves out addresses that look like file names; a page opened at one, such as a
            // version number, is still the web app's.
            app.Use((context, next) =>
            {
                if (context.GetEndpoint() is null && HttpMethods.IsGet(context.Request.Method) && Path.HasExtension(context.Request.Path.Value)
                    && context.Request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase))
                {
                    context.Request.Path = "/index.html";
                }

                return next(context);
            });
            app.UseStaticFiles(options);
            app.MapFallbackToFile("index.html", options).AllowAnonymous();
        }
    }
}
