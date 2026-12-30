namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class PublicNetworkTests
{
    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("2606:4700::1111", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.20.0.1", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("169.254.1.1", false)]
    [InlineData("100.100.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("::", false)]
    [InlineData("fe80::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("::ffff:127.0.0.1", false)]
    [InlineData("64:ff9b::7f00:1", false)]
    [InlineData("2002:c0a8:101::1", false)]
    public void OnlyTheInternetCounts(string address, bool expected)
        => Assert.Equal(expected, new PublicNetwork().IsPublic(System.Net.IPAddress.Parse(address)));

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("localhost")]
    [InlineData("[::1]")]
    public async Task AProxyTunnelsNowhereOnThisComputer(string host)
    {
        using System.Net.Sockets.TcpListener local = new(System.Net.IPAddress.Loopback, 0);
        local.Start();
        int port = ((System.Net.IPEndPoint)local.LocalEndpoint).Port;
        await using IGuardedProxy proxy = new IGuardedProxy.Factory(new PublicNetwork()).Create();
        using HttpClient client = new(new HttpClientHandler { Proxy = new System.Net.WebProxy(proxy.Address) });

        using System.Net.Sockets.TcpClient direct = new();
        await direct.ConnectAsync(proxy.Address.Host, proxy.Address.Port);
        System.Net.Sockets.NetworkStream stream = direct.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"CONNECT {host}:{port} HTTP/1.1\r\n\r\n"));
        string answer = await new StreamReader(stream).ReadToEndAsync();

        Assert.StartsWith("HTTP/1.1 403", answer);
        Assert.False(local.Pending());
    }

    [Fact]
    public async Task AProxyCarriesBytesBothWays()
    {
        using System.Net.Sockets.TcpListener echo = new(System.Net.IPAddress.Loopback, 0);
        echo.Start();
        Mock<IPublicNetwork> network = new();
        network.Setup(item => item.Connect("example.test", 443, It.IsAny<CancellationToken>())).Returns(async () =>
        {
            System.Net.Sockets.Socket socket = new(System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp);
            await socket.ConnectAsync(echo.LocalEndpoint);
            return socket;
        });
        await using IGuardedProxy proxy = new IGuardedProxy.Factory(network.Object).Create();
        using System.Net.Sockets.TcpClient client = new();
        await client.ConnectAsync(proxy.Address.Host, proxy.Address.Port);
        System.Net.Sockets.NetworkStream stream = client.GetStream();

        await stream.WriteAsync(Encoding.ASCII.GetBytes("CONNECT example.test:443 HTTP/1.1\r\nHost: example.test\r\n\r\n"));
        byte[] head = new byte["HTTP/1.1 200 Connection Established\r\n\r\n".Length];
        await stream.ReadExactlyAsync(head);
        using System.Net.Sockets.TcpClient server = await echo.AcceptTcpClientAsync();
        await stream.WriteAsync("ping"u8.ToArray());
        byte[] asked = new byte[4];
        await server.GetStream().ReadExactlyAsync(asked);
        await server.GetStream().WriteAsync("pong"u8.ToArray());
        byte[] answered = new byte[4];
        await stream.ReadExactlyAsync(answered);

        Assert.StartsWith("HTTP/1.1 200", Encoding.ASCII.GetString(head));
        Assert.Equal("ping", Encoding.ASCII.GetString(asked));
        Assert.Equal("pong", Encoding.ASCII.GetString(answered));
    }
}
