namespace Markwardt.Portal.Dev.Tests;

public sealed class WorkspaceTests
{
    [Fact]
    public async Task WhoJoinsByAnInviteLinkGetsItsRole()
    {
        await using Rig rig = await Rig.Create();
        rig.Invites.Add(new() { Id = "link", Url = "https://portal.test/invite", Joined = ["outsider"] });
        await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Data.Invites.Add(new() { Id = "link", MakerId = "owner", Role = Role.Developer }));

        await rig.Tick();

        MembersView members = await rig.Send("owner", new GetMembers { SuiteId = rig.SuiteId });
        Assert.Contains(members.Members, member => member.User.Id == "outsider" && member.Role == Role.Developer);
    }

    [Fact]
    public async Task ABackupKeepsTheRecordsAndTheWorkerIsAskedForTheRest()
    {
        await using Rig rig = await Rig.Create();

        await rig.Admin(new BackupNow { SuiteId = rig.SuiteId });

        BackUpSuite request = Assert.Single(rig.Worker.Of<BackUpSuite>());
        Assert.True(File.Exists(Path.Combine(request.Destination, "suite.db")));
    }

    [Fact]
    public async Task WhatIsSavedIsStillThereAfterARestart()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        Database database = new();
        SuiteState read = new(rig.SuiteId, rig.Store.Suite(rig.SuiteId)!.Location);

        await database.Load(read.File, read.All);

        Assert.Equal("Something is wrong\nWith details.", read.Changes.Find(change)!.Report);
    }

    [Theory]
    [InlineData("graph TD;\n  A[Start] --> B[End];")]
    [InlineData("graph LR; A[Start]-->B[End]")]
    [InlineData("flowchart TD;\n  A[Start] --> B[End]")]
    public async Task AFlowchartWhoseHeaderEndsInASemicolonIsDrawn(string source)
    {
        await using Rig rig = await Rig.Create();

        TextResult drawn = await rig.Send("developer", new DrawDiagram { Source = source });

        Assert.Contains("Start", drawn.Text, StringComparison.Ordinal);
        Assert.Contains("End", drawn.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADiagramIsDrawnAsAnImage()
    {
        await using Rig rig = await Rig.Create();

        TextResult drawn = await rig.Send("developer", new DrawDiagram { Source = "graph TD\n  A --> B" });

        Assert.StartsWith("<svg", drawn.Text.TrimStart(), StringComparison.Ordinal);
    }
}
