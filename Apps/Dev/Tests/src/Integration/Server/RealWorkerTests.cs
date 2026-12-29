namespace Markwardt.Portal.Dev.Tests;

/// <summary>The server against a real worker, without isolation and with the stand-in engine.</summary>
public sealed class RealWorkerTests
{
    private static async Task Until(Rig rig, Func<Task<bool>> done, string what)
    {
        System.Diagnostics.Stopwatch waited = System.Diagnostics.Stopwatch.StartNew();
        while (!await done())
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(90), "Waited too long for " + what);
            using CancellationTokenSource limit = new(TimeSpan.FromSeconds(2));
            try
            {
                await rig.Get<IEventProcessor>().Pump(limit.Token);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    private static Task UntilState(Rig rig, string change, ChangeState state)
        => Until(rig, async () => (await rig.Change(change)).Summary.State == state, $"the change to be {state}");

    [Fact]
    public async Task AChangeIsReportedWorkedOnMergedReleasedAndBackedUp()
    {
        string root = Directory.CreateTempSubdirectory("devs-").FullName;
        string socket = Path.Combine(root, "w.sock");
        await using WebApplication worker = Markwardt.Portal.Dev.Worker.WorkerHost.Build(new() { Socket = socket, Data = Path.Combine(root, "data"), IsDirect = true, IsStandIn = true });
        await worker.StartAsync();
        try
        {
            await using Rig rig = await Rig.Create(listen: true, socket: socket);
            await rig.Send("developer", new AskHelp { SuiteId = rig.SuiteId, Text = "What is a line?" });
            await rig.Get<IHelpDesk>().Settle();
            HelpView help = await rig.Send("developer", new GetHelp { SuiteId = rig.SuiteId });
            Assert.Equal("The stand-in's answer to: What is a line?", help.Messages[^1].Text);

            string change = await rig.Report(text: "Add a greeting\nIt should say hello.");
            await Until(rig, async () => (await rig.Change(change)).Summary.Title == "Add a greeting", "the title");
            await rig.Send("developer", new SendPrompt
            {
                ChangeId = change,
                Text = "write hello.txt hello\nwrite Publish.cs File.WriteAllText(System.IO.Path.Combine(System.Environment.GetEnvironmentVariable(\"DEV_OUTPUT\")!, \"app.dll\"), \"built\");\n"
                    + "write actions.json {\"publish\":{\"script\":\"Publish.cs\"}}",
            });
            await UntilState(rig, change, ChangeState.Ready);

            ChangedFiles changed = await rig.Send("developer", new GetChangedFiles { ChangeId = change });
            Assert.Contains(changed.Files, file => file.Path == "hello.txt");
            FileContent content = await rig.Send("developer", new ReadFile { Target = new() { ProductId = rig.ProductId, ChangeId = change }, Path = "hello.txt" });
            Assert.StartsWith("hello", content.Text, StringComparison.Ordinal);

            await rig.Send("developer", new SetComplete { ChangeId = change, Complete = true });
            await rig.Send("developer", new MergeChange { ChangeId = change });
            await UntilState(rig, change, ChangeState.Merged);
            FileList files = await rig.Send("developer", new ListFiles { Target = new() { ProductId = rig.ProductId, LineId = rig.LineId }, Path = "" });
            Assert.Contains(files.Files, entry => entry.Name == "hello.txt");

            string release = (await rig.Send("manager", new MakeRelease { LineId = rig.LineId, Notes = "First." })).Id;
            await Until(rig, async () => (await rig.Send("manager", new GetRelease { ReleaseId = release })).Summary.State is RunState.Succeeded or RunState.Failed, "the release");
            ReleaseView view = await rig.Send("manager", new GetRelease { ReleaseId = release });
            Assert.True(view.Summary.State == RunState.Succeeded, view.Failure + "\n" + view.Output);
            Assert.Equal("app.dll", Assert.Single(view.Files).Name);
            Assert.Equal(ChangeState.Released, (await rig.Change(change)).Summary.State);

            using HttpClient browser = new() { BaseAddress = new(rig.App.Urls.First() + "/") };
            browser.DefaultRequestHeaders.Add("X-Test-User", "developer");
            using HttpResponseMessage zip = await browser.GetAsync($"{DevRoutes.Zip}?product={rig.ProductId}&release={release}");
            Assert.Equal(HttpStatusCode.OK, zip.StatusCode);
            using System.IO.Compression.ZipArchive archive = new(await zip.Content.ReadAsStreamAsync());
            Assert.Contains(archive.Entries, entry => entry.FullName == "hello.txt");

            await rig.Send("owner", new BackupNow { SuiteId = rig.SuiteId });
            SuiteSettings settings = await rig.Send("owner", new GetSuiteSettings { SuiteId = rig.SuiteId });
            Assert.Null((await rig.Send("owner", new GetSuite { SuiteId = rig.SuiteId })).BackupWarning);
            await rig.Send("owner", new RestoreSuiteBackup { SuiteId = rig.SuiteId, Backup = settings.Backups[0] });
            Assert.Equal(ChangeState.Released, (await rig.Change(change)).Summary.State);
            files = await rig.Send("developer", new ListFiles { Target = new() { ProductId = rig.ProductId, LineId = rig.LineId }, Path = "" });
            Assert.Contains(files.Files, entry => entry.Name == "hello.txt");
        }
        finally
        {
            await worker.StopAsync();
            using System.Diagnostics.Process remove = System.Diagnostics.Process.Start("sh", ["-c", "chmod -R u+w \"$1\"; rm -rf \"$1\"", "sh", root]);
            await remove.WaitForExitAsync();
        }
    }
}
