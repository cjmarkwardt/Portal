namespace Markwardt.Portal.Dev.Tests;

/// <summary>A runner is called after its computer until renamed, and keeps the name.</summary>
public sealed class RunnerNameTests
{
    [Fact]
    public async Task ARenamedRunnerKeepsItsNameWhenRegisteredAgain()
    {
        await using Rig rig = await Rig.Create();
        RunnerRig runner = await RunnerRig.Register(rig, "developer");

        await rig.Send("developer", new RenameRunner { RunnerId = runner.Id, Name = " Attic " });

        Assert.Equal("Attic", await Named(rig));
        await RunnerRig.Register(rig, "developer");
        Assert.Equal("Attic", await Named(rig));
        await rig.Send("developer", new RemoveRunner { RunnerId = runner.Id });
        await RunnerRig.Register(rig, "developer");
        Assert.Equal("Attic", await Named(rig));
    }

    [Fact]
    public async Task ARunnerIsRenamedOnlyByItsAccountAndToAName()
    {
        await using Rig rig = await Rig.Create();
        RunnerRig runner = await RunnerRig.Register(rig, "developer");

        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new RenameRunner { RunnerId = runner.Id, Name = "Mine" }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new RenameRunner { RunnerId = runner.Id, Name = "  " }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new RenameRunner { RunnerId = runner.Id, Name = new string('a', 81) }));

        Assert.Equal("Laptop", await Named(rig));
    }

    private static async Task<string> Named(Rig rig)
        => (await rig.Send("developer", new GetRunners())).Runners.Single().Name;
}
