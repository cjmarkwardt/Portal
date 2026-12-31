namespace Markwardt.Portal.Dev.Tests;

public sealed class AgentSummaryTests
{
    [Fact]
    public async Task ALevelsBarMarksHowFarThroughItsWindowItIs()
    {
        string html = await Render(new() { Name = "Week", Percent = 40, Resets = DateTimeOffset.Now.AddDays(1.75), Length = TimeSpan.FromDays(7) });

        Assert.Contains("<span class=\"usage-tick\" style=\"left:75%\"></span>", html, StringComparison.Ordinal);
        Assert.Contains("title=\"40% used, 75% of time passed\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWindowOfUnknownLengthHasNoMark()
    {
        string html = await Render(new() { Name = "Tokens", Percent = 40, Resets = DateTimeOffset.Now.AddDays(1) });

        Assert.Contains("class=\"usage-bar\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("usage-tick", html, StringComparison.Ordinal);
    }

    private static async Task<string> Render(UsageWindow window)
    {
        AgentView view = new()
        {
            Agent = new() { Id = "agent", Name = "Coder", DefaultLevelId = "level", Levels = [new() { Id = "level", Name = "Standard" }] },
            Usage = [new() { LevelId = "level", IsAvailable = true, Groups = [new() { Engines = [new() { IsInUse = true, IsAvailable = true, Windows = [window] }] }] }],
        };
        await using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
        await using HtmlRenderer renderer = new(provider, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<Client.Parts.AgentSummary>(ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(Client.Parts.AgentSummary.View)] = view }))).ToHtmlString());
    }
}
