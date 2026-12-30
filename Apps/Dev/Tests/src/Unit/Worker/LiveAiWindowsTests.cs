namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class LiveAiWindowsTests
{
    [Fact]
    public void ALimitKeepsWhatItIsOnAndHasNoLengthWhereNoneIsKnown()
    {
        DateTimeOffset now = DateTimeOffset.UnixEpoch;

        IReadOnlyList<UsageWindow> windows = LiveAiEngine.Windows(
        [
            new Markwardt.LiveAi.PromptWindow { Name = "Week", Used = 0.318, Length = TimeSpan.FromDays(7), ReadAt = now, ResetsAt = now.AddDays(1) },
            new Markwardt.LiveAi.PromptWindow { Name = "Monthly (Fable)", Used = 1, Length = TimeSpan.Zero, ReadAt = now, Scope = "Fable" },
        ]);

        Assert.Equal(
            [
                new UsageWindow { Name = "Week", Percent = 31.8, Length = TimeSpan.FromDays(7), Resets = now.AddDays(1) },
                new UsageWindow { Name = "Monthly (Fable)", Percent = 100, Scope = "Fable" },
            ],
            windows);
    }
}
