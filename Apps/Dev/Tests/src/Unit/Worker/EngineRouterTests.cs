namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class EngineRouterTests
{
    private readonly Mock<IEngine> live = new();

    private readonly Mock<IEngine> standIn = new();

    [Theory]
    [InlineData(true, ProviderKind.Claude, true)]
    [InlineData(true, ProviderKind.StandIn, true)]
    [InlineData(false, ProviderKind.Claude, false)]
    public async Task TheStandInTakesEverythingWhenItIsOn(bool isOn, ProviderKind provider, bool isStandIn)
    {
        ListProviderModels request = new() { Provider = provider };

        await Router(isOn).Models(request);

        standIn.Verify(item => item.Models(request, default), isStandIn ? Times.Once() : Times.Never());
        live.Verify(item => item.Models(request, default), isStandIn ? Times.Never() : Times.Once());
    }

    [Fact]
    public void TheStandInIsNotThereOutsideTests()
        => Assert.Throws<WorkerException>(() => { _ = Router(false).Models(new() { Provider = ProviderKind.StandIn }); });

    private EngineRouter Router(bool isStandIn)
        => new(new WorkerOptions { Socket = "s", Data = "d", IsDirect = true, IsStandIn = isStandIn }, live.Object, standIn.Object);
}
