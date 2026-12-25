namespace Markwardt.Portal;

/// <summary>
/// Waits for a started app to answer.
/// </summary>
internal interface IHealthProbe
{
    /// <summary>Waits until the app answers its health check.</summary>
    Task<HealthReport> Wait(string id, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class HealthProbe(IAppClients clients, IAppRunner runner, PortalConfig config) : IHealthProbe
{
    /// <inheritdoc />
    public async Task<HealthReport> Wait(string id, CancellationToken cancellation = default)
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(config.StartTimeoutSeconds))
        {
            HealthReport? report = await Ask(id, cancellation);
            if (report is not null)
            {
                return report.Protocol == PortalProtocol.Version
                    ? report
                    : throw new PortalException($"It was built with Portal.Sdk {report.Sdk}, which this portal cannot talk to.");
            }

            if (await runner.State(id, cancellation) is AppState.Restarting or AppState.Failed)
            {
                throw new PortalException("It ended while starting. Its log says why.");
            }

            await Task.Delay(200, cancellation);
        }

        throw new PortalException($"It did not answer within {config.StartTimeoutSeconds} seconds.");
    }

    private async Task<HealthReport?> Ask(string id, CancellationToken cancellation)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, $"http://app{PortalProtocol.HealthPath}");
            using HttpResponseMessage response = await clients.Get(id).SendAsync(request, limit.Token);
            return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<HealthReport>(PortalProtocol.Json, limit.Token) : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or SocketException or JsonException or OperationCanceledException && !cancellation.IsCancellationRequested)
        {
            return null;
        }
    }
}
