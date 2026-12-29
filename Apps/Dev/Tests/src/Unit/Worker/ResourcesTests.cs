namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class ResourcesTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("resources-").FullName;

    public void Dispose()
        => Directory.Delete(folder, true);

    [Fact]
    public void WhatIsNotSetFollowsTheComputer()
    {
        Mock<ISettingsStore> settings = new();
        settings.Setup(item => item.Current).Returns(new WorkerSettings { VmMemoryGb = 3 });
        Resources resources = new(new WorkerOptions { Socket = "s", Data = folder }, settings.Object);

        WorkerSettings effective = resources.Effective;
        MachineInfo machine = resources.Machine;

        Assert.Equal((3, machine.DefaultCpus, machine.DefaultSuiteDiskGb), (effective.VmMemoryGb, effective.VmCpus, effective.SuiteDiskGb));
        Assert.InRange(machine.DefaultCpus, 1, machine.Cpus);
        Assert.True(machine.MemoryGb > 0 && machine.DiskGb > 0);
    }

    [Fact]
    public void TheMemoryOfEveryProgramStartedByOneIsAddedUp()
    {
        foreach ((int id, int parent, int size) in ((int, int, int)[])[(1, 0, 900), (10, 1, 50), (11, 10, 100), (12, 11, 25), (20, 1, 400)])
        {
            Directory.CreateDirectory(Path.Combine(folder, $"{id}"));
            File.WriteAllText(Path.Combine(folder, $"{id}", "status"), $"Name:\tx\nPPid:\t{parent}\nVmRSS:\t{size} kB\n");
        }

        MemoryGauge gauge = new(Mock.Of<IResources>(), null);

        Assert.Equal(125 * 1024, gauge.Programs(folder, 10));
    }
}
