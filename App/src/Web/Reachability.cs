namespace Markwardt.Portal;

/// <summary>
/// Checks that a public address really arrives at this portal.
/// </summary>
internal interface IReachability
{
    /// <summary>Tells whether an address arrives here.</summary>
    Task<bool> Reaches(string url, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Reachability(HttpClient http, PortalInstance instance) : IReachability
{
    /// <summary>Gets the path every host of the portal answers with the run's identifier.</summary>
    public static string PingPath { get; } = $"{PortalProtocol.ReservedPath}/ping";

    /// <inheritdoc />
    public async Task<bool> Reaches(string url, CancellationToken cancellation = default)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            return (await http.GetStringAsync($"{url}{PingPath}", limit.Token)).Contains(instance.Id, StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException && !cancellation.IsCancellationRequested)
        {
            return false;
        }
    }
}
