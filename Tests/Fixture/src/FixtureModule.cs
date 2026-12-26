namespace Markwardt.Portal.Fixture;

/// <summary>
/// A module that misbehaves as its settings file says, so that tests can tell what the portal does then.
/// </summary>
internal sealed class FixtureModule : IPortalModule
{
    /// <inheritdoc />
    public void Add(WebApplicationBuilder builder)
    {
        if (builder.Configuration["Behavior"]?.Trim() == "start")
        {
            builder.Services.AddHostedService<FailingService>();
        }
    }

    /// <inheritdoc />
    public void Use(WebApplication app)
    {
        if (app.Configuration["Behavior"]?.Trim() == "load")
        {
            throw new InvalidOperationException("The fixture was told not to load.");
        }

        app.MapGet("/", (IConfiguration configuration) => $"{configuration["Settings:word"]} {Interlocked.Increment(ref Counter.Value)}");
        app.MapGet("/throw", string () => throw new InvalidOperationException("The fixture was asked to throw."));
    }
}

/// <summary>
/// Counts what outlives the module's web app, which is what says whether its code was loaded anew.
/// </summary>
internal static class Counter
{
    /// <summary>The count.</summary>
    public static int Value;
}

/// <summary>
/// Fails as the module starts.
/// </summary>
internal sealed class FailingService : IHostedService
{
    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
        => throw new InvalidOperationException("The fixture was told not to start.");

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}
