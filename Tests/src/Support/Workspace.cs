namespace Markwardt.Portal.Tests;

/// <summary>A suite with a maintained library and a rolling app that uses it.</summary>
internal sealed record Workspace(DevPortal Dev, string Suite, string Library, string LibraryLine, string App, string AppLine)
{
    public static async Task<Workspace> Create(DevPortal dev)
    {
        DevUser admin = dev.Admin;
        string suite = (await admin.Send(new CreateSuite { Name = "Suite" })).Id;
        // The server runs no AI: an agent of an engine on a runner is added to the suite, which makes it the default.
        DevRunner runner = await dev.Runner(admin);
        string engine = (await admin.Send(new SaveEngine { RunnerId = runner.Id, Engine = new() { Id = string.Empty, Name = "Claude", Provider = ProviderKind.Claude, ApiKey = "key" } })).Id;
        string level = Guid.NewGuid().ToString("n");
        AgentInfo coder = new() { Id = string.Empty, Name = "Coder", DefaultLevelId = level, Levels = [new() { Id = level, Name = "Standard", Groups = [[new AgentTarget { EngineId = engine }]] }] };
        string agent = (await admin.Send(new SaveAgent { Agent = coder })).Id;
        await admin.Send(new AddSuiteAgent { SuiteId = suite, AgentId = agent, IsShared = true });
        string library = (await admin.Send(new CreateProduct { SuiteId = suite, Name = "Library", Kind = ProductKind.Maintained })).Id;
        string app = (await admin.Send(new CreateProduct { SuiteId = suite, Name = "App", Kind = ProductKind.Rolling })).Id;
        string libraryLine = (await admin.Send(new GetProduct { ProductId = library })).Lines[0].Id;
        string appLine = (await admin.Send(new GetProduct { ProductId = app })).Lines[0].Id;
        await admin.Send(new SetLineUses { LineId = appLine, UsedLineIds = [libraryLine] });
        return new(dev, suite, library, libraryLine, app, appLine);
    }

    public async Task<DevUser> Member(string email, DevRole role)
    {
        DevUser user = await Dev.Account(email);
        await Dev.Admin.Send(new AddMember { SuiteId = Suite, UserId = user.Id, Role = role });
        return user;
    }

    public async Task<IReadOnlyList<string>> Files(DevUser user, string product, string line)
        => [.. (await user.Send(new ListFiles { Target = new() { ProductId = product, LineId = line }, Path = string.Empty })).Files.Select(file => file.Name)];

    public async Task<ReleaseView> Release(string line)
    {
        DevUser admin = Dev.Admin;
        string id = (await admin.Send(new MakeRelease { LineId = line, Notes = "Notes." })).Id;
        ReleaseView view = await admin.Send(new GetRelease { ReleaseId = id });
        await admin.Until(async () => (view = await admin.Send(new GetRelease { ReleaseId = id })).Summary.State is RunState.Succeeded or RunState.Failed, () => "the release");
        Assert.True(view.Summary.State == RunState.Succeeded, view.Failure + "\n" + view.Output);
        return view;
    }
}
