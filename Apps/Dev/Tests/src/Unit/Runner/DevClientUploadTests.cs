namespace Markwardt.Portal.Dev.Tests;

public sealed class DevClientUploadTests : IDisposable
{
    private readonly string file = Path.GetTempFileName();

    public void Dispose()
        => File.Delete(file);

    [Fact]
    public async Task ASmallFileGoesWhole()
    {
        PartServer server = new();
        await Send(server, 1000);

        Assert.Equal(await File.ReadAllBytesAsync(file), server.Taken);
        Assert.DoesNotContain("upload=", Assert.Single(server.Requests), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALargeFileGoesInPartsAndOnFromTheLastThatArrived()
    {
        // The second request is answered by what stands in front, and then the server has lost what it had.
        PartServer server = new() { FailAt = 2, LoseAt = 4 };

        await Send(server, (DevRoutes.PartSize * 2) + 10);

        Assert.Equal(await File.ReadAllBytesAsync(file), server.Taken);
        Assert.Equal(
            [0L, DevRoutes.PartSize, DevRoutes.PartSize, DevRoutes.PartSize * 2L, 0, DevRoutes.PartSize, DevRoutes.PartSize * 2L],
            server.Offsets);
    }

    [Fact]
    public async Task AServerThatTakesOnlyWholeFilesIsSentTheWholeFile()
    {
        PartServer server = new() { IsOld = true };

        await Send(server, DevRoutes.PartSize + 10);

        Assert.Equal(await File.ReadAllBytesAsync(file), server.Taken);
        Assert.Equal(2, server.Requests.Count);
    }

    private async Task Send(PartServer server, int size)
    {
        await File.WriteAllBytesAsync(file, RandomNumberGenerator.GetBytes(size));
        using HttpClient http = new(server.Handler);
        await new DevClient(http, "https://dev.test", "token").Upload("job", "a.bin", file);
    }
}
