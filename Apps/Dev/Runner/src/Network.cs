namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// How this computer reaches the places a script downloads from.
/// </summary>
internal interface INetwork
{
    /// <summary>Whether a host cannot be reached over IPv6 while it can over IPv4.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Whether that is so.</returns>
    Task<bool> IsIpv6Broken(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="host">The host that is tried.</param>
/// <param name="port">The port.</param>
/// <param name="wait">How long each try has.</param>
/// <param name="resolve">Finds a host's addresses.</param>
/// <param name="reach">Tries to connect to an address.</param>
internal sealed class Network(string host, int port, TimeSpan wait, Func<string, CancellationToken, Task<IPAddress[]>>? resolve = null, Func<IPEndPoint, CancellationToken, Task>? reach = null) : INetwork
{
    /// <inheritdoc />
    public async Task<bool> IsIpv6Broken(CancellationToken cancellation = default)
    {
        IPAddress[] addresses;
        try
        {
            addresses = await (resolve is null ? Dns.GetHostAddressesAsync(host, cancellation) : resolve(host, cancellation)).WaitAsync(wait, cancellation);
        }
        catch (Exception exception) when (exception is SocketException or TimeoutException)
        {
            return false;
        }

        // Where only IPv6 works, turning it off would leave nothing.
        return addresses.FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetworkV6) is { } six
            && !await Reaches(six, cancellation)
            && addresses.FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork) is { } four
            && await Reaches(four, cancellation);
    }

    private async Task<bool> Reaches(IPAddress address, CancellationToken cancellation)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(wait);
        IPEndPoint target = new(address, port);
        try
        {
            if (reach is null)
            {
                using Socket socket = new(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                await socket.ConnectAsync(target, limit.Token);
            }
            else
            {
                await reach(target, limit.Token);
            }

            return true;
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException && !cancellation.IsCancellationRequested)
        {
            return false;
        }
    }
}
