namespace Markwardt.Portal.Dev.Tests;

public sealed class AgentUsageViewTests
{
    [Fact]
    public async Task AnAgentsBarMarksHowFarThroughItsWindowItIs()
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

    [Fact]
    public async Task ItsModelsAreNamedAboveItsUsage()
        => Assert.Contains("Claude Opus 5.6 High", await Render(new() { Name = "Week", Percent = 40 }), StringComparison.Ordinal);

    private static async Task<string> Render(UsageWindow window)
    {
        AgentUsage usage = new()
        {
            IsAvailable = true,
            Groups = [new() { Models = [new() { Provider = ProviderKind.Claude, Model = "opus 5.6", Effort = "high" }], Engines = [new() { IsInUse = true, IsAvailable = true, Windows = [window] }] }],
        };
        await using ServiceProvider provider = new ServiceCollection().AddSingleton(Mock.Of<IDevApi>()).BuildServiceProvider();
        await using HtmlRenderer renderer = new(provider, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<Client.Parts.AgentUsageView>(ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(Client.Parts.AgentUsageView.Usage)] = usage }))).ToHtmlString());
    }
}
