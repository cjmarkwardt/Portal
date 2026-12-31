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
}
