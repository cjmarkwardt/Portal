namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>
/// The real isolation: an Incus virtual machine with containers, on this computer. What is made for the test is removed again,
/// apart from the firewall rules that setting up may add, which are the computer's to keep.
/// </summary>
public sealed class VirtualMachineTests
{
    private readonly string setup = """
        File.WriteAllText("/usr/local/share/dev-setup-marker", "installed by setup " + Environment.GetEnvironmentVariable("TOKEN"));
        """;

    private readonly string action = """
        Console.WriteLine($"secret={Environment.GetEnvironmentVariable("TOKEN")}");
        File.WriteAllText(Path.Combine(Environment.GetEnvironmentVariable("DEV_OUTPUT")!, "made.txt"), File.ReadAllText("/usr/local/share/dev-setup-marker"));
        """;

    [VirtualMachineFact]
    public async Task WorkRunsInAContainerOfAVirtualMachineCutOffFromThisComputerAndItsNetworks()
    {
        bool hadNetwork = (await Command("incus", "network", "show", "devbr0")).Code == 0;
        System.Net.Sockets.TcpListener listener = new(System.Net.IPAddress.Any, 0);
        listener.Start();
        WorkerFixture worker = await WorkerFixture.Start(false, false);
        string instance = $"dev-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(worker.Data))))[..10]}";

        try
        {
            await worker.Send(new Configure { Settings = new WorkerSettings { VmCpus = 4, VmMemoryGb = 4, VmDiskGb = 20, SuiteDiskGb = 10 } });
            await SetUp(worker);
            await worker.Send(new CreateRepository { Suite = worker.Suite, ProductId = "p1", LineId = "l1" });

            await Files(worker);
            await Questions(worker);
            await Passing(worker);
            await Network(worker, ((System.Net.IPEndPoint)listener.LocalEndpoint).Port);
            await Stopping(worker, instance);
            await Actions(worker);
            await Caching(worker);
            await Saving(worker, instance);
            await Keeping(worker);
            await Importing(worker, instance);
            if (Environment.GetEnvironmentVariable("DEV_VM_NO_ENGINE") != "1")
            {
                await RealEngine(worker);
            }
        }
        finally
        {
            try
            {
                await worker.Send(new DeleteSuiteData { Suite = worker.Suite });
            }
            finally
            {
                await Command("incus", "delete", "--force", instance);

                if (!hadNetwork)
                {
                    await Command("incus", "network", "delete", "devbr0");
                    await Command("incus", "network", "acl", "delete", "devbr0-isolated");
                }

                listener.Stop();
                await worker.DisposeAsync();
            }
        }
    }

    private async Task SetUp(WorkerFixture worker)
    {
        IsolationSetup state = await worker.Send(new SetUpIsolation());
        System.Diagnostics.Stopwatch time = System.Diagnostics.Stopwatch.StartNew();

        while (!state.IsReady && state.IsBusy && time.Elapsed < TimeSpan.FromMinutes(15))
        {
            await Task.Delay(TimeSpan.FromSeconds(5));
            state = await worker.Send(new CheckIsolation());
        }

        Assert.True(state.IsReady, $"{state.Output} {string.Join("; ", state.Checks.Where(check => !check.IsMet).Select(check => $"{check.Name}: {check.Detail}"))}");
        Assert.True((await worker.Send(new GetStatus())).IsIsolated);
    }

    private async Task Files(WorkerFixture worker)
    {
        string escaped = $"/tmp/dev-escape-{Guid.NewGuid():N}";
        WorkerEvent end = await worker.Do("c1", $"write hello.txt hi\nrun cat hello.txt > copy.txt && uname -n > host.txt\nwrite .gitattributes *.bin filter=lfs diff=lfs merge=lfs -text\nrun ln -s /tmp leak\nwrite leak/{Path.GetFileName(escaped)} x\nrun head -c 6000000 /dev/urandom > big.bin\nrun git init -q inner && echo x > inner/x");

        Assert.True(end.Kind == WorkerEventKind.Completed, $"{end.Kind} {end.Text}");
        Assert.Equal("hi", await worker.Text(worker.Change("c1"), "copy.txt"));
        Assert.NotEqual(Environment.MachineName, (await worker.Text(worker.Change("c1"), "host.txt"))!.Trim());
        Assert.False(File.Exists(escaped), "A link must not lead to this computer.");
        FileList files = await worker.Send(new ListTree { Suite = worker.Suite, Tree = worker.Change("c1") });
        Assert.Equal(6000000, files.Files.Single(file => file.Name == "big.bin").Size);
        Assert.Null((await worker.Merge("c1")).Problem);
    }

    private async Task Questions(WorkerFixture worker)
    {
        string commit = (await worker.Send(new GetHead { Suite = worker.Suite, ProductId = "p1", LineId = "l1" })).Text;
        AskAbout about = new() { Suite = worker.Suite, ChangeId = "c1", SessionId = "chat-1", Products = [worker.App with { Commit = commit }], Engine = worker.Engine, Prompt = "> read hello.txt\n> read ../.attachments/history.md\n> write hello.txt\n> write more.txt\n> read hello.txt", Instructions = "Only read.", Record = "All of it." };

        Assert.Equal("hi\nAll of it.\nRefused.\nRefused.\nhi", (await worker.Send(about)).Text);
        Assert.Equal("hi", (await worker.Send(about with { Prompt = "> read hello.txt" })).Text);
    }

    // What Live AI itself does with the files of a change: its program works beside them, and its temporary folder is the
    // one commands have.
    private async Task Passing(WorkerFixture worker)
    {
        await worker.Do("c1", "run echo left > $LIVEAI_TEMP/left.txt");
        ISandbox sandbox = worker.Get<ISandbox>();
        IFileProgram program = worker.Get<IFileProgram>();
        SuiteSpace space = await sandbox.Open(worker.Suite);
        ChangeCopy copy = await worker.Get<ICopyStore>().Ensure(space, "c1", worker.App);
        await using IWorkEnvironment environment = await sandbox.Enter(new EnvironmentSpec { Space = space, Copy = copy });
        Assert.Empty(Directory.GetFileSystemEntries(environment.TempFolder!));
        int started = 0;
        Mock<Markwardt.LiveAi.IToolProcessStarter> starter = new();
        starter.Setup(item => item.Start(It.IsAny<Markwardt.LiveAi.PromptToolCommand>()))
            .Returns<Markwardt.LiveAi.PromptToolCommand>(command =>
            {
                Assert.Equal((program.Command, environment.Folder, environment.TempFolder), (command.Command, command.WorkspaceFolder, command.TempFolder));
                started++;
                return environment.StartFiles()!;
            });
        await using Markwardt.LiveAi.Prompter prompter = new(worker.Folder("liveai"), environment: new() { ToolProcesses = starter.Object, FileToolCommand = program.Command });

        await using (Markwardt.LiveAi.IPromptSession session = await prompter.Create(new Markwardt.LiveAi.ClaudeSetup { WorkspacePath = environment.Folder }, new() { TempFolder = environment.TempFolder }))
        {
            List<string> found = [];
            await foreach (Markwardt.LiveAi.StoreEntry entry in session.Workspace.List("", true))
            {
                found.Add(entry.Path);
            }

            System.Diagnostics.Stopwatch time = System.Diagnostics.Stopwatch.StartNew();
            await session.Workspace.Copy("app/big.bin", ".liveai-temp/big.bin");
            Console.WriteLine($"Copying 6 MB in the machine took {time.Elapsed}.");
            Assert.Contains("app/big.bin", found);
            Assert.True(started >= 2);
            Assert.Equal("6000000", (await Output(environment, "stat -c %s $LIVEAI_TEMP/big.bin")).Trim());
            Assert.Equal("", await Output(environment, "echo made > $LIVEAI_TEMP/made.txt"));
            Assert.Equal("made", (await File.ReadAllTextAsync(Path.Combine(environment.TempFolder!, "made.txt"))).Trim());
            Assert.Equal("", await Output(environment, "mkdir $LIVEAI_TEMP/nested && ln -s /work/app $LIVEAI_TEMP/nested/app"));
        }

        Assert.Contains("big.bin", await Output(environment, "ls -A /work/app"));

        Assert.DoesNotContain("made.txt", await Output(environment, "ls -A $LIVEAI_TEMP"));
        Assert.DoesNotContain("made.txt", await Output(environment, "ls -A /work /work/app"));
    }

    private async Task<string> Output(IWorkEnvironment environment, string command)
    {
        using System.Diagnostics.Process process = environment.Start(environment.Folder, command, environment.TempFolder);
        process.StandardInput.Close();
        Task<string> error = process.StandardError.ReadToEndAsync();
        string output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.Equal("", await error);
        return output;
    }

    private async Task Network(WorkerFixture worker, int port)
    {
        List<string> own = [.. System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(item => item.GetIPProperties().UnicastAddresses)
            .Select(item => item.Address)
            .Where(item => item.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(item))
            .Select(item => item.ToString())
            .Distinct()];
        string bridge = (await Command("incus", "network", "get", "devbr0", "ipv4.address")).Output.Trim().Split('/')[0];
        List<string> targets = [.. own.Append(bridge).Distinct().Select(address => $"{address}:{port}")];

        // Something of the local network that answers this computer, so that not reaching it from inside means something.
        foreach (System.Net.IPAddress gateway in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(item => item.GetIPProperties().GatewayAddresses)
            .Select(item => item.Address)
            .Where(item => item.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork))
        {
            foreach (int open in (int[])[53, 80, 443])
            {
                if (await Answers(gateway, open))
                {
                    targets.Add($"{gateway}:{open}");
                    break;
                }
            }
        }

        string probe = string.Join(" ", targets.Select(target => $"(timeout 5 bash -c \"</dev/tcp/{target.Replace(":", "/", StringComparison.Ordinal)}\" 2>/dev/null && echo REACHED {target} || echo refused {target});"));
        WorkerEvent end = await worker.Do("c2", $"run {{ {probe} }} > probe.txt\nrun curl -sS -m 30 -o /dev/null -w '%{{http_code}}' https://api.nuget.org/v3/index.json > internet.txt 2>&1");

        Assert.True(end.Kind == WorkerEventKind.Completed, end.Text);
        string probed = (await worker.Text(worker.Change("c2"), "probe.txt"))!;
        Console.WriteLine($"Probed from the container:\n{probed}");
        Assert.DoesNotContain("REACHED", probed);
        Assert.Equal(targets.Count, probed.Split('\n').Count(line => line.StartsWith("refused", StringComparison.Ordinal)));
        Assert.Equal("200", await worker.Text(worker.Change("c2"), "internet.txt"));
    }

    private async Task Stopping(WorkerFixture worker, string instance)
    {
        StartJob job = worker.Work("c3", "status going\nrun sleep 3147");
        await worker.Send(job);
        await worker.Until(item => item.JobId == job.JobId && item.Text == "going");
        await Task.Delay(TimeSpan.FromSeconds(5));
        Assert.Equal(0, (await Command("incus", "exec", instance, "--", "pgrep", "-f", "sleep 3147")).Code);

        await worker.Send(new CancelJob { JobId = job.JobId });
        await Task.Delay(TimeSpan.FromSeconds(5));

        Assert.NotEqual(0, (await Command("incus", "exec", instance, "--", "pgrep", "-f", "sleep 3147")).Code);
    }

    private async Task Actions(WorkerFixture worker)
    {
        string Line(string content) => content.Replace("\n", "\\n", StringComparison.Ordinal);
        await worker.Do("c4", $$"""write setup.cs {{Line(setup)}}""" + "\n" + $"write action.cs {Line(action)}" + "\n" + """write actions.json {"setup":"setup.cs"}""");
        string output = worker.Folder("out");

        Dictionary<string, string> others = new() { ["app/setup.cs"] = setup, ["app/actions.json"] = """{"setup":"setup.cs"}""" };
        await worker.Send(worker.Script("run1", "action.cs", action, others) with { ChangeId = "c4", OutputFolder = output, Secrets = new Dictionary<string, string> { ["TOKEN"] = "hunter2hunter2" } });
        WorkerEvent end = await worker.End("run1");

        string printed = string.Concat(worker.Events.Where(item => item.JobId == "run1" && item.Kind == WorkerEventKind.Output).Select(item => item.Text));
        Assert.True(end.Success, end.Text + printed);
        Assert.Contains("secret=", printed);
        Assert.DoesNotContain("hunter2", printed);

        // Setup gets no secrets.
        Assert.Equal("installed by setup ", await File.ReadAllTextAsync(Path.Combine(output, "made.txt")));

        StartJob job = worker.Work("c4", "run cat /usr/local/share/dev-setup-marker > marker.txt");
        await worker.Send(job);
        Assert.Equal(WorkerEventKind.Completed, (await worker.End(job.JobId)).Kind);
        Assert.StartsWith("installed by setup", await worker.Text(worker.Change("c4"), "marker.txt"));
    }

    // Only runs of merged code add to the product's package cache: a change reads it and keeps what it adds to itself.
    private async Task Caching(WorkerFixture worker)
    {
        string add = "File.WriteAllText(\"/cache/merged.txt\", \"merged\");";
        string change = "File.AppendAllText(\"/cache/merged.txt\", \" changed\"); File.WriteAllText(\"/cache/change.txt\", \"x\"); Console.WriteLine(File.ReadAllText(\"/cache/merged.txt\"));";
        string check = "Console.WriteLine($\"{File.ReadAllText(\"/cache/merged.txt\")}|{File.Exists(\"/cache/change.txt\")}|{File.Exists(\"/cache/ai.txt\")}|\");";
        await worker.Do("c6", $"write add.cs {add}\nwrite change.cs {change}\nwrite check.cs {check}");
        Assert.Null((await worker.Merge("c6")).Problem);

        await Script(worker, "cache1", null, "add.cs", add);
        Assert.Contains("merged changed", await Script(worker, "cache2", "c6", "change.cs", change));
        StartJob job = worker.Work("c7", "run cat /cache/merged.txt > seen.txt && echo y > /cache/ai.txt");
        await worker.Send(job);
        Assert.Equal(WorkerEventKind.Completed, (await worker.End(job.JobId)).Kind);

        Assert.Equal("merged", await worker.Text(worker.Change("c7"), "seen.txt"));
        Assert.Contains("merged|False|False|", await Script(worker, "cache3", null, "check.cs", check));
    }

    // Idle copies go and come back, tidying removes what is not used, and the suite's disk gives space back.
    private async Task Saving(WorkerFixture worker, string instance)
    {
        ResourceUse before = await worker.Send(new GetSuiteResources { Suite = worker.Suite });
        Console.WriteLine($"Disk: {string.Join(", ", before.DiskParts.Select(part => $"{part.Name} {part.Bytes}"))}");
        Assert.NotEmpty(before.DiskParts);

        Assert.True((await worker.Send(new FreeCopy { Suite = worker.Suite, ChangeId = "c7" })).IsFreed);
        await worker.Do("c7", "run cp seen.txt again.txt");
        Assert.Equal("merged", await worker.Text(worker.Change("c7"), "again.txt"));
        await worker.Do("c8", "write .gitignore large.tmp\nrun head -c 300000000 /dev/urandom > large.tmp\nrun sync");
        string image = Path.Combine(worker.Suite.Location, "disk.img");
        long full = await Used(image);
        await worker.Send(new DeleteCopy { Suite = worker.Suite, ChangeId = "c8" });

        await worker.Send(new TidySuite { Suite = worker.Suite, Keep = new Dictionary<string, IReadOnlyList<string>>() });

        long after = await Used(image);
        Console.WriteLine($"disk.img took {full} bytes, {after} after tidying.");
        Assert.True(full - after > 200_000_000, $"disk.img took {full} bytes and still {after}.");
        Console.WriteLine((await Command("incus", "exec", instance, "--user", "1000", "--env", "XDG_RUNTIME_DIR=/run/user/1000", "--env", "HOME=/home/dev", "--cwd", "/home/dev", "--", "podman", "images")).Output);
    }

    private async Task<long> Used(string file)
        => long.Parse((await Command("du", "-B1", file)).Output.Split('\t')[0], CultureInfo.InvariantCulture);

    private async Task<string> Script(WorkerFixture worker, string jobId, string? changeId, string script, string content)
    {
        await worker.Send(worker.Script(jobId, script, content) with { ChangeId = changeId });
        WorkerEvent end = await worker.End(jobId);
        string printed = string.Concat(worker.Events.Where(item => item.JobId == jobId && item.Kind == WorkerEventKind.Output).Select(item => item.Text));
        Assert.True(end.Success, end.Text + printed);
        return printed;
    }

    private async Task Keeping(WorkerFixture worker)
    {
        ResourceUse use = await worker.Send(new GetSuiteResources { Suite = worker.Suite });
        Console.WriteLine($"Resources: {use}");
        Assert.True(use.MemoryBytes > 0 && use.DiskBytes > 0);

        using (ZipArchive archive = await worker.Zip(worker.Line()))
        {
            Assert.Equal(6000000, archive.Entries.Single(entry => entry.FullName.EndsWith("big.bin", StringComparison.Ordinal)).Length);
        }

        Assert.Equal("hi", await worker.Text(worker.Line(), "hello.txt"));
        await worker.Stop();
        await worker.Run();
        Assert.Equal("hi", await worker.Text(worker.Line(), "hello.txt"));
    }

    private async Task Importing(WorkerFixture worker, string instance)
    {
        ImportRepository request = new() { Suite = worker.Suite, ProductId = "imported", LineId = "l1", Url = "https://github.com/octocat/Hello-World.git" };
        await worker.Send(request);
        Assert.StartsWith("Hello World", await worker.Text(worker.Line("imported"), "README"));

        // An address nothing answers, so that the import is still under way when it is cancelled.
        Task<ImportResult> stuck = worker.Send(request with { ProductId = "stuck", Url = "https://192.0.2.1/a.git" });
        await Task.Delay(TimeSpan.FromSeconds(5));
        Assert.Equal(0, (await Command("incus", "exec", instance, "--", "pgrep", "-f", "192.0.2.1")).Code);
        await worker.Send(new CancelImport { ProductId = "stuck" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => stuck);
        Assert.NotEqual(0, (await Command("incus", "exec", instance, "--", "pgrep", "-f", "192.0.2.1")).Code);
    }

    // Uses the sign-in of the claude command of this computer, with a small model and a tiny prompt.
    private async Task RealEngine(WorkerFixture worker)
    {
        await worker.Stop();
        worker.IsStandIn = false;
        await worker.Run();
        StartJob job = worker.Work("c5", "Create product/ok.txt containing exactly OK. Then run `uname -n > node.txt` in the shell, in product/. Reply with one word.") with
        {
            Product = new ProductSource { ProductId = "p1", Name = "product", LineId = "l1" },
            Engine = new EngineSpec { EngineId = "claude", Provider = ProviderKind.Claude, Model = "haiku" }
        };

        await worker.Send(job);
        WorkerEvent end = await worker.End(job.JobId);

        Assert.True(end.Kind == WorkerEventKind.Completed, $"{end.Kind} {end.Text}");
        Console.WriteLine($"Claude said: {end.Text}. Tokens: {worker.Events.Where(item => item.JobId == job.JobId).Sum(item => item.Tokens)}");
        Assert.Equal("OK", (await worker.Text(worker.Change("c5"), "ok.txt"))!.Trim());
        Assert.NotEqual(Environment.MachineName, (await worker.Text(worker.Change("c5"), "node.txt"))!.Trim());
    }

    private async Task<bool> Answers(System.Net.IPAddress address, int port)
    {
        using System.Net.Sockets.TcpClient client = new();
        using CancellationTokenSource limit = new(TimeSpan.FromSeconds(2));

        try
        {
            await client.ConnectAsync(address, port, limit.Token);
            return true;
        }
        catch (Exception exception) when (exception is System.Net.Sockets.SocketException or OperationCanceledException)
        {
            return false;
        }
    }

    private async Task<(int Code, string Output)> Command(string name, params string[] arguments)
    {
        System.Diagnostics.ProcessStartInfo start = new(name) { RedirectStandardOutput = true, RedirectStandardError = true };

        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using System.Diagnostics.Process process = System.Diagnostics.Process.Start(start)!;
        Task<string> error = process.StandardError.ReadToEndAsync();
        string output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        await error;
        return (process.ExitCode, output);
    }
}
