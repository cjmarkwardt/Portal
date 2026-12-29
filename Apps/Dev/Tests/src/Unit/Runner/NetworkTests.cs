namespace Markwardt.Portal.Dev.Tests;

/// <summary>When IPv6 is turned off for a script: only where it fails and IPv4 works.</summary>
public sealed class NetworkTests
{
    private readonly IPAddress six = IPAddress.Parse("2001:db8::1");

    private readonly IPAddress four = IPAddress.Parse("192.0.2.1");

    [Theory]
    [InlineData(true, true, false, true, true)]
    [InlineData(true, true, true, true, false)]
    [InlineData(true, true, false, false, false)]
    [InlineData(true, false, false, true, false)]
    [InlineData(false, true, false, true, false)]
    public async Task IsBrokenWhereOnlyIpv4Connects(bool hasSix, bool hasFour, bool sixWorks, bool fourWorks, bool isBroken)
    {
        IPAddress[] addresses = [.. hasSix ? new[] { six } : [], .. hasFour ? new[] { four } : []];
        Network network = new("host", 443, TimeSpan.FromSeconds(1), (_, _) => Task.FromResult(addresses), (target, _) =>
            (target.Address.Equals(six) ? sixWorks : fourWorks) ? Task.CompletedTask : throw new System.Net.Sockets.SocketException());

        Assert.Equal(isBroken, await network.IsIpv6Broken());
    }

    [Fact]
    public async Task IsNotBrokenWhereTheNameCannotBeFound()
    {
        Network network = new("host", 443, TimeSpan.FromSeconds(1), (_, _) => throw new System.Net.Sockets.SocketException());

        Assert.False(await network.IsIpv6Broken());
    }
}
