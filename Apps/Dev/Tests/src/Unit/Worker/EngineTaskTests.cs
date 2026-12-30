namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class EngineTaskTests
{
    [Theory]
    [InlineData("Help", false, true, false)]
    [InlineData("Question", false, false, false)]
    [InlineData("Title", false, false, false)]
    [InlineData("Work", true, true, true)]
    public void AHelpQuestionMayOnlyReadTheWeb(string kind, bool commands, bool web, bool images)
    {
        EngineTask task = new() { Kind = Enum.Parse<EngineTaskKind>(kind), ChangeId = "c", Engine = new() { EngineId = "e", Provider = ProviderKind.Claude }, Environment = Mock.Of<IWorkEnvironment>(), MakesImages = true };

        Assert.Equal((commands, web, images), (task.MayRunCommands, task.MayUseWeb, task.MayMakeImages));
    }
}
