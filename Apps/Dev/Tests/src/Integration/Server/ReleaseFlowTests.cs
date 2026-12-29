namespace Markwardt.Portal.Dev.Tests;

/// <summary>Merges, lines, releases, actions and the files, against a real worker.</summary>
public sealed class ReleaseFlowTests
{
    private static async Task<ReleaseView> Release(LiveRig live, string release)
    {
        ReleaseView? view = null;
        await live.Until(async () => (view = await live.Rig.Send("manager", new GetRelease { ReleaseId = release })).Summary.State is RunState.Succeeded or RunState.Failed, "the release");
        return view!;
    }

    [Fact]
    public async Task ConflictingChangesAreBothMergedAndOneTheAiCannotResolveFails()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        await live.Merged("write a.txt start\\n");
        string first = await rig.Report();
        string second = await rig.Report();
        string third = await rig.Report();
        await live.Work(first, "write a.txt first\\n\nwrite big.bin " + new string('1', 10));
        await live.Work(second, "write a.txt second\\n");
        await live.Work(third, "write a.txt third\\n\nunresolvable");
        await live.Merge(first);
        await live.Merge(second);

        await rig.Send("developer", new SetComplete { ChangeId = third, Complete = true });
        await rig.Send("developer", new MergeChange { ChangeId = third });
        ChangeView failed = await live.Until(third, ChangeState.Failed);
        string merged = (await live.Read("a.txt"))!;

        Assert.Contains("first", merged, StringComparison.Ordinal);
        Assert.Contains("second", merged, StringComparison.Ordinal);
        Assert.DoesNotContain("<<<<<<<", merged, StringComparison.Ordinal);
        Assert.DoesNotContain("third", merged, StringComparison.Ordinal);
        Assert.Equal("The conflict cannot be resolved.", failed.FailureReason);
        Assert.Equal("third\n", await live.Read("a.txt", third));
    }

    [Fact]
    public async Task TheAiFixesAFailingCheckAndTheReleaseIsDownloadedRetiredAndRestored()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        await rig.Send("owner", new SaveSecret { ProductId = rig.ProductId, Name = "KEY", Value = "hunter22-secret", Actions = ["Publish"] });
        await live.Merged("write Check.cs return System.IO.File.Exists(\"ok\") ? 0 : 1;\n"
            + "write Publish.cs System.Console.WriteLine(System.Environment.GetEnvironmentVariable(\"KEY\")); System.IO.File.WriteAllText(System.IO.Path.Combine(System.Environment.GetEnvironmentVariable(\"DEV_OUTPUT\")!, \"app.dll\"), \"built\");\n"
            + "write actions.json {\"check\":{\"script\":\"Check.cs\"},\"publish\":{\"script\":\"Publish.cs\"}}\n"
            + "write .standin-fix say Added the file the check wants.\\nwrite ok yes");

        string release = (await rig.Send("manager", new MakeRelease { LineId = rig.LineId, Notes = "Notes." })).Id;
        ReleaseView view = await Release(live, release);

        Assert.True(view.Summary.State == RunState.Succeeded, view.Failure + "\n" + view.Output);
        Assert.Equal("0.1.0", view.Summary.Version);
        Assert.Contains("***", view.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter22-secret", view.Output, StringComparison.Ordinal);
        Assert.Equal("yes", await live.Read("ok"));
        ReleasedChange fix = Assert.Single(view.Changes, change => change.Title == "Added the file the check wants.");
        Assert.Equal(ChangeState.Released, (await rig.Change(fix.ChangeId)).Summary.State);
        Assert.Contains((await rig.Send("developer", new GetChangedFiles { ChangeId = fix.ChangeId })).Files, file => file.Path == "ok");

        using HttpClient visitor = live.Browser(null);
        string root = $"{DevRoutes.Releases}{rig.SuiteId}/{rig.ProductId}/";
        using HttpResponseMessage refused = await visitor.GetAsync(root + "latest");
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        string token = (await rig.Send("manager", new CreateToken { ProductId = rig.ProductId, Name = "Portal" })).Text;
        JsonElement latest = await visitor.GetFromJsonAsync<JsonElement>($"{root}latest?major=0&minor=1&token={token}");
        Assert.Equal("0.1.0", latest.GetProperty("version").GetString());
        JsonElement file = Assert.Single(latest.GetProperty("files").EnumerateArray().ToList());
        Assert.Equal(5, file.GetProperty("size").GetInt64());
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData("built"u8.ToArray())), file.GetProperty("sha256").GetString());
        Assert.Equal("built", await visitor.GetStringAsync($"{root}0.1.0/files/app.dll?token={token}"));
        using HttpRequestMessage bearer = new(HttpMethod.Get, root + "0.1.0");
        bearer.Headers.Authorization = new("Bearer", token);
        using HttpResponseMessage allowed = await visitor.SendAsync(bearer);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);

        await rig.Send("manager", new SetReleaseState { ReleaseId = release, Retired = true });
        using HttpResponseMessage gone = await visitor.GetAsync($"{root}latest?token={token}");
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        JsonElement retired = await visitor.GetFromJsonAsync<JsonElement>($"{root}0.1.0?token={token}");
        Assert.Empty(retired.GetProperty("files").EnumerateArray().ToList());
        Assert.Equal("Notes.", retired.GetProperty("notes").GetString());
        await rig.Send("manager", new SetReleaseState { ReleaseId = release, Retired = false });
        await live.Until(async () => (await rig.Send("manager", new GetRelease { ReleaseId = release })) is { Summary.IsRetired: false, Files.Count: 1 }, "the rebuild");
    }

    [Fact]
    public async Task RemoteActionsRunOnLinesAndChangesWithSecretsOnlyOnMergedCode()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        await live.Merged("write Say.cs string? key = System.Environment.GetEnvironmentVariable(\"KEY\"); System.Console.WriteLine(key is null ? \"none\" : \"key \" + key); System.IO.File.WriteAllText(System.IO.Path.Combine(System.Environment.GetEnvironmentVariable(\"DEV_OUTPUT\")!, \"out.txt\"), System.IO.Path.GetFileName(System.Environment.CurrentDirectory));\n"
            + "write Setup.cs System.Console.WriteLine(System.Environment.GetEnvironmentVariable(\"KEY\"));\n"
            + "write actions.json {\"setup\":{\"script\":\"Setup.cs\"},\"actions\":[{\"name\":\"Say\",\"script\":\"Say.cs\",\"server\":true}]}");
        await rig.Send("owner", new SaveSecret { ProductId = rig.ProductId, Name = "KEY", Value = "hunter22-secret", Actions = ["Say"] });
        string change = await rig.Report();
        await live.Work(change, "write note.txt x");
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new RunAction { ProductId = rig.ProductId, Name = "Say", LineId = rig.LineId }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new RunAction { ProductId = rig.ProductId, Name = "Shout", LineId = rig.LineId }));
        ActionList listed = await rig.Send("developer", new GetActions { ProductId = rig.ProductId, ChangeId = change });
        Assert.Equal([("Setup", "Setup.cs", ActionKind.Setup), ("Say", "Say.cs", ActionKind.Custom)], listed.Actions.Select(action => (action.Name, action.Script, action.Kind)));
        Assert.True(listed.CanRun);
        Assert.Null(listed.Problem);

        async Task<RunInfo> Run(RunAction request)
        {
            string run = (await rig.Send("developer", request)).Id;
            RunInfo? info = null;
            await live.Until(async () => (info = await rig.Send("developer", new GetRun { RunId = run })).State is RunState.Succeeded or RunState.Failed, "the run");
            Assert.True(info!.State == RunState.Succeeded, info.Output);
            return info;
        }

        RunInfo line = await Run(new() { ProductId = rig.ProductId, Name = "Say", LineId = rig.LineId });
        RunInfo unmerged = await Run(new() { ProductId = rig.ProductId, Name = "Say", ChangeId = change });

        Assert.Contains("key ***", line.Output, StringComparison.Ordinal);
        Assert.Contains("none", unmerged.Output, StringComparison.Ordinal);
        Assert.Equal("out.txt", Assert.Single(line.Files).Name);
        using HttpClient browser = live.Browser("developer");
        Assert.Equal("App", await browser.GetStringAsync($"api/runs/{line.Id}/files/out.txt"));
    }

    [Fact]
    public async Task FilesAreBrowsedSearchedAndTheSuiteSearched()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        string change = await live.Merged("write src/Greeting.txt hello there\\nand: more:1\nwrite src/big.txt " + new string('x', 30));
        FileTarget line = new() { ProductId = rig.ProductId, LineId = rig.LineId };

        FileList root = await rig.Send("developer", new ListFiles { Target = line, Path = "" });
        FileList folder = await rig.Send("developer", new ListFiles { Target = line, Path = "src" });
        SearchHits names = await rig.Send("developer", new SearchFiles { Target = line, Query = "greet" });
        SearchHits contents = await rig.Send("developer", new SearchFiles { Target = line, Query = "MORE:", Contents = true });
        SearchHits none = await rig.Send("developer", new SearchFiles { Target = line, Query = "absent", Contents = true });
        SearchResults suite = await rig.Send("developer", new Search { SuiteId = rig.SuiteId, Text = "Greeting" });
        ChangedFiles changed = await rig.Send("developer", new GetChangedFiles { ChangeId = change });

        Assert.True(Assert.Single(root.Files).IsFolder);
        Assert.Equal(["big.txt", "Greeting.txt"], folder.Files.Select(file => file.Name));
        Assert.Equal("src/Greeting.txt", Assert.Single(names.Hits).Path);
        Assert.Equal(("src/Greeting.txt", 2, "and: more:1"), contents.Hits.Select(hit => (hit.Path, hit.Line ?? 0, hit.Text ?? "")).Single());
        Assert.Empty(none.Hits);
        Assert.Contains(suite.Results, result => result.Kind == "change");
        Assert.Equal(2, changed.Files.Count);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new SearchFiles { Target = line, Query = "greet" }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new ReadFile { Target = line, Path = "../suite.db" }));
    }

    [Fact]
    public async Task AReleaseFailsWhenTheAiCannotFixTheCheckAndAFailingSetupDoesNotStopTheWork()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        await live.Merged("write Setup.cs return 3;\nwrite Check.cs return 1;\nwrite actions.json {\"setup\":{\"script\":\"Setup.cs\"},\"check\":{\"script\":\"Check.cs\"}}");
        string change = await rig.Report();
        await live.Work(change, "write a.txt 1");

        string release = (await rig.Send("manager", new MakeRelease { LineId = rig.LineId })).Id;
        ReleaseView view = await Release(live, release);

        Assert.Equal(RunState.Failed, view.Summary.State);
        Assert.Equal("1", await live.Read("a.txt", change));
        Assert.Equal("0.1.0", (await rig.Send("manager", new PreviewRelease { LineId = rig.LineId })).Version);
        Assert.Contains("There is no publish action, so the release has no files.", (await rig.Send("manager", new PreviewRelease { LineId = rig.LineId })).Warnings);
    }

    [Fact]
    public async Task AnUnreadableActionsFileIsReportedAndStopsARelease()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        await live.Merged("write actions.json {\"check\":");

        ActionList listed = await rig.Send("developer", new GetActions { ProductId = rig.ProductId, LineId = rig.LineId });
        ReleasePreview preview = await rig.Send("manager", new PreviewRelease { LineId = rig.LineId });
        string release = (await rig.Send("manager", new MakeRelease { LineId = rig.LineId })).Id;
        ReleaseView view = await Release(live, release);

        Assert.Empty(listed.Actions);
        Assert.StartsWith("actions.json: It is not valid JSON", listed.Problem, StringComparison.Ordinal);
        Assert.Contains(preview.Warnings, warning => warning.StartsWith("The release would fail on actions.json", StringComparison.Ordinal));
        Assert.Equal(RunState.Failed, view.Summary.State);
        Assert.Contains("actions.json", view.Failure, StringComparison.Ordinal);
    }
}
