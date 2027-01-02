namespace Markwardt.Portal.Dev.Tests;

public sealed class DevStateTests
{
    [Fact]
    public async Task WhoIsLookingChangingHasWhatIsShownLoadedAgain()
    {
        Mock<IDevApi> api = new();
        Session visitor = new();
        Session member = new() { User = new() { Id = "u1", Name = "Kim" } };
        Session current = visitor;
        api.Setup(item => item.Send(It.IsAny<IRequest<Session>>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => current);
        using DevState state = new(api.Object);
        int changes = 0;
        state.Changed += () => changes++;

        // Nothing is out of date before the first load.
        await state.Recheck();
        Assert.Null(state.Session);

        await state.Refresh();
        await state.Recheck();
        Assert.Equal(0, changes);

        current = member;
        await state.Recheck();
        Assert.Equal((1, "u1"), (changes, state.Session!.User!.Id));
    }

    [Fact]
    public async Task OnlyAViewOfWhatChangedIsToldAndAskingGoesOnFromWhatItWasLoadedWith()
    {
        Mock<IDevApi> api = new();
        api.Setup(item => item.Send(It.IsAny<IRequest<Session>>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Session());
        System.Threading.Channels.Channel<(WaitChanges Request, TaskCompletionSource<WaitResult> Answer)> asked = System.Threading.Channels.Channel.CreateUnbounded<(WaitChanges, TaskCompletionSource<WaitResult>)>();
        api.Setup(item => item.Send(It.IsAny<IRequest<WaitResult>>(), It.IsAny<CancellationToken>())).Returns((IRequest<WaitResult> request, CancellationToken cancellation) =>
        {
            WaitChanges wait = (WaitChanges)request;
            if (wait.Watched.Count == 0)
            {
                return Task.FromResult(new WaitResult { Version = 10 });
            }

            TaskCompletionSource<WaitResult> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
            cancellation.Register(() => answer.TrySetCanceled(cancellation));
            asked.Writer.TryWrite((wait, answer));
            return answer.Task;
        });
        async Task<(WaitChanges Request, TaskCompletionSource<WaitResult> Answer)> Next() => await asked.Reader.ReadAsync(new CancellationTokenSource(TimeSpan.FromSeconds(30)).Token);
        using DevState state = new(api.Object);
        System.Threading.Channels.Channel<string> told = System.Threading.Channels.Channel.CreateUnbounded<string>();
        Watched first = new() { ChangeId = "a" };
        Watched second = new() { ChangeId = "b" };
        object view = new();
        object other = new();
        state.Follow(view, first, 10, () => told.Writer.TryWrite("a"));
        state.Follow(other, second, 10, () => told.Writer.TryWrite("b"));
        await state.Load();

        (WaitChanges request, TaskCompletionSource<WaitResult> answer) = await Next();
        Assert.Equal(10, request.After);
        Assert.Equal([first, second], request.Watched);
        answer.SetResult(new() { Version = 12, Changed = [1] });
        Assert.Equal("b", await told.Reader.ReadAsync());

        // Another page is opened with what was there at 11, while it is waited for what comes after 12.
        (request, _) = await Next();
        Assert.Equal(12, request.After);
        state.Unfollow(other);
        Watched third = new() { ProductId = "c" };
        state.Follow(other, third, 11, () => told.Writer.TryWrite("c"));
        (request, answer) = await Next();
        Assert.Equal(11, request.After);
        Assert.Equal([first, third], request.Watched.OrderBy(watched => watched.ProductId is not null));
        answer.SetResult(new() { Version = 13, Changed = [request.Watched.ToList().IndexOf(third)] });
        Assert.Equal("c", await told.Reader.ReadAsync());
        Assert.False(told.Reader.TryRead(out _));
    }
}
