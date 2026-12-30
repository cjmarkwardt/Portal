namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The internet as the server may reach it for someone else: never itself or its local networks, where things answer
/// that trust whoever is there.
/// </summary>
internal interface IPublicNetwork
{
    /// <summary>Says whether an address is one of the internet.</summary>
    /// <param name="address">The address.</param>
    /// <returns>Whether it is.</returns>
    bool IsPublic(IPAddress address);

    /// <summary>Connects to a host, only at addresses of the internet.</summary>
    /// <param name="host">Its name or address.</param>
    /// <param name="port">The port.</param>
    /// <param name="cancellation">Cancels the attempt.</param>
    /// <returns>The connection.</returns>
    /// <exception cref="WorkerException">The host has no such address.</exception>
    /// <exception cref="SocketException">It could not be found or reached.</exception>
    Task<Socket> Connect(string host, int port, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class PublicNetwork : IPublicNetwork
{
    private readonly IPNetwork[] closed =
    [
        .. ((string[])["0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.0.0.0/24", "192.168.0.0/16", "198.18.0.0/15", "224.0.0.0/4", "240.0.0.0/4"]).Select(range => IPNetwork.Parse(range))
    ];

    // Every address of the IPv6 internet is in this range, which leaves out those of one computer or network.
    private readonly IPNetwork global = IPNetwork.Parse("2000::/3");

    private readonly IPNetwork translated = IPNetwork.Parse("64:ff9b::/96");

    private readonly IPNetwork tunnelled = IPNetwork.Parse("2002::/16");

    /// <inheritdoc />
    public bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        // Addresses that stand for an IPv4 one lead where that one does.
        if (address.AddressFamily == AddressFamily.InterNetworkV6 && (translated.Contains(address) || tunnelled.Contains(address)))
        {
            return IsPublic(new IPAddress(address.GetAddressBytes().AsSpan(translated.Contains(address) ? 12 : 2, 4)));
        }

        bool isOfRange = address.AddressFamily == AddressFamily.InterNetwork ? !closed.Any(range => range.Contains(address)) : global.Contains(address);
        return isOfRange && !IsOwn(address);
    }

    /// <inheritdoc />
    public async Task<Socket> Connect(string host, int port, CancellationToken cancellation = default)
    {
        IPAddress[] found = await Dns.GetHostAddressesAsync(host.Trim('[', ']'), cancellation);
        IPAddress[] allowed = [.. found.Where(IsPublic)];

        if (allowed.Length == 0)
        {
            throw new WorkerException("The server in the address could not be reached. One on a local network cannot be.");
        }

        Socket socket = new(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };

        try
        {
            // The checked addresses themselves, so that the name cannot come to mean another one in between.
            await socket.ConnectAsync(allowed, port, cancellation);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    // This computer under any of its addresses, and whatever shares a network of its with it over IPv6, where those of a
    // local network look like any other.
    private bool IsOwn(IPAddress address)
        => NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(item => item.GetIPProperties().UnicastAddresses)
            .Any(own => own.Address.AddressFamily == address.AddressFamily
                && (address.AddressFamily == AddressFamily.InterNetwork || own.PrefixLength is <= 0 or > 128
                    ? own.Address.GetAddressBytes().AsSpan().SequenceEqual(address.GetAddressBytes())
                    : Shares(own.Address.GetAddressBytes(), address.GetAddressBytes(), own.PrefixLength)));

    private bool Shares(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second, int bits)
        => first[..(bits / 8)].SequenceEqual(second[..(bits / 8)]) && (bits % 8 == 0 || first[bits / 8] >> (8 - bits % 8) == second[bits / 8] >> (8 - bits % 8));
}
