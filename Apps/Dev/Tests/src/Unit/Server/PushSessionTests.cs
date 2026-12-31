namespace Markwardt.Portal.Dev.Tests;

public sealed class PushSessionTests
{
    [Fact]
    public async Task PushStopsWhenTheSignInItWasTurnedOnInEnds()
    {
        await using Rig rig = await Rig.Create();
        TaskCompletionSource<string> sent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Push.Setup(item => item.Send(It.IsAny<SubscriptionData>(), It.IsAny<ReadOnlyMemory<byte>>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((SubscriptionData subscription, ReadOnlyMemory<byte> _, string _, string _, CancellationToken _) => sent.TrySetResult(subscription.SessionId))
            .ReturnsAsync(false);
        await rig.Send("developer", new Subscribe { Endpoint = "https://push.test/1", P256dh = new string('a', 87), Auth = new string('b', 22) });

        await rig.Get<IStore>().Run(() => rig.Get<INotifier>().Notify(["developer"], "Title", "Text", "suites/x"));

        Assert.Equal("session-developer", await sent.Task.WaitAsync(TimeSpan.FromSeconds(10)));

        rig.SignedOut.Add("session-developer");
        await rig.Get<IStore>().Run(() => rig.Get<INotifier>().Notify(["developer"], "Again", "Text", "suites/x"));

        for (int attempt = 0; attempt < 100 && rig.Get<IStore>().Global.Subscriptions.Any(); attempt++)
        {
            await Task.Delay(50);
        }

        Assert.Empty(rig.Get<IStore>().Global.Subscriptions);
    }
}
