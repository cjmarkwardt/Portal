namespace Markwardt.Portal.Dev.Tests;

public sealed class DevApiUploadTests
{
    private static readonly string answer = """{"id":"one","name":"a.bin","size":1,"isImage":false,"url":"https://dev.test/a"}""";

    [Fact]
    public async Task ALargeFileGoesInPartsAndIsReadAgainWhereTheServerLostIt()
    {
        PartServer server = new() { FailAt = 2, LoseAt = 4, Whole = answer };
        byte[] content = RandomNumberGenerator.GetBytes((DevRoutes.PartSize * 2) + 10);
        int opened = 0;
        using HttpClient http = new(server.Handler) { BaseAddress = new("https://dev.test/") };

        Attachment taken = await new DevApi(http).Upload("suite", "a.bin", () =>
        {
            opened++;
            return new MemoryStream(content);
        }, content.Length);

        Assert.Equal("one", taken.Id);
        Assert.Equal(content, server.Taken);
        Assert.Equal(2, opened);
    }

    [Fact]
    public async Task ASmallFileGoesWhole()
    {
        PartServer server = new() { Whole = answer };
        using HttpClient http = new(server.Handler) { BaseAddress = new("https://dev.test/") };

        await new DevApi(http).Upload("suite", "a.bin", () => new MemoryStream([1, 2, 3]), 3);

        Assert.Equal([1, 2, 3], server.Taken);
        Assert.DoesNotContain("upload=", Assert.Single(server.Requests), StringComparison.Ordinal);
    }
}
