namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class RemovalGateTests
{
    [Fact]
    public async Task OneAtATimeHoldsASuiteAndAnotherSuiteIsApart()
    {
        RemovalGate gate = new();
        IDisposable first = await gate.Hold(Space("a"));
        Task<IDisposable> second = gate.Hold(Space("a"));
        (await gate.Hold(Space("b"))).Dispose();

        Assert.False(second.IsCompleted);
        first.Dispose();

        (await second.WaitAsync(TimeSpan.FromSeconds(10))).Dispose();
    }

    private static SuiteSpace Space(string id)
        => new() { Suite = new SuiteRef { Id = id, Location = "/none" }, Machine = new Mock<IMachine>().Object, Root = "/none", Gate = new SemaphoreSlim(1, 1) };
}
