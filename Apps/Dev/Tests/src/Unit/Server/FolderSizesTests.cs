namespace Markwardt.Portal.Dev.Tests;

public sealed class FolderSizesTests
{
    [Fact]
    public async Task FoldersAreMeasuredAtMostEveryTenMinutes()
    {
        string folder = Directory.CreateTempSubdirectory("dev-sizes-").FullName;
        try
        {
            ManualTime time = new();
            FolderSizes sizes = new(time);
            await File.WriteAllTextAsync(Path.Combine(folder, "a"), "12345");

            Assert.Equal([("Files", 5L), ("Gone", 0L)], await Measure(sizes, folder));
            await File.WriteAllTextAsync(Path.Combine(folder, "b"), "123");
            time.Pass(TimeSpan.FromMinutes(9));
            Assert.Equal(5, (await Measure(sizes, folder))[0].Bytes);
            time.Pass(TimeSpan.FromMinutes(1));
            Assert.Equal(8, (await Measure(sizes, folder))[0].Bytes);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static async Task<IReadOnlyList<(string Name, long Bytes)>> Measure(FolderSizes sizes, string folder)
        => [.. (await sizes.Measure("s", [("Files", [folder]), ("Gone", [Path.Combine(folder, "none")])])).Select(part => (part.Name, part.Bytes))];
}
