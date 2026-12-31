namespace Markwardt.Portal.Tests;

/// <summary>
/// Notes what arrives at a portal and how it is answered, ahead of everything the portal does itself.
/// </summary>
internal sealed class RequestLog : IStartupFilter
{
    private readonly ConcurrentQueue<Arrival> arrivals = new();

    /// <summary>Gets what has been answered so far.</summary>
    public IReadOnlyList<Arrival> Arrivals => [.. arrivals];

    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        => app =>
        {
            app.Use(async (context, then) =>
            {
                string method = context.Request.Method;
                string host = context.Request.Host.Host;
                string path = context.Request.Path.Value ?? "/";
                string origin = context.Request.Headers.Origin.ToString();
                bool hadSession = context.Request.Cookies.ContainsKey("__Secure-portal_session");
                try
                {
                    await then(context);
                }
                finally
                {
                    arrivals.Enqueue(new Arrival(method, host, path, origin, hadSession, context.Response.StatusCode));
                }
            });
            next(app);
        };

    /// <summary>A request that arrived.</summary>
    /// <param name="Method">Its method.</param>
    /// <param name="Host">The name it was sent to.</param>
    /// <param name="Path">The path asked for.</param>
    /// <param name="Origin">The page it says it is from.</param>
    /// <param name="HadSession">Whether the login cookie came with it.</param>
    /// <param name="Status">What it was answered.</param>
    internal sealed record Arrival(string Method, string Host, string Path, string Origin, bool HadSession, int Status);
}
