namespace Markwardt.Portal.Dev.Tests;

public sealed class PartUploadTests
{
    private static readonly string upload = new('c', 32);

    private static HttpClient Client(Rig rig, string user)
    {
        HttpClient client = new() { BaseAddress = new(rig.App.Urls.First() + "/") };
        client.DefaultRequestHeaders.Add("X-Test-User", user);
        client.DefaultRequestHeaders.Add("X-Dev", "1");
        return client;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Answer)> Post(HttpClient client, string path, long offset, long size, byte[] part)
    {
        using HttpResponseMessage response = await client.PostAsync($"{path}&upload={upload}&offset={offset}&size={size}", new ByteArrayContent(part));
        return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    [Fact]
    public async Task AnAttachmentSentInPartsIsTakenOnceWhole()
    {
        await using Rig rig = await Rig.Create(listen: true);
        rig.AddUser("developer");
        using HttpClient client = Client(rig, "developer");
        string path = $"{DevRoutes.Attachments}?suite={rig.SuiteId}&name=big.bin";

        (_, JsonElement first) = await Post(client, path, 0, 5, [1, 2, 3]);
        (_, JsonElement again) = await Post(client, path, 0, 5, [1, 2, 3]);
        (HttpStatusCode status, JsonElement whole) = await Post(client, path, 3, 5, [4, 5]);

        Assert.Equal(3, first.GetProperty("received").GetInt64());
        Assert.Equal(3, again.GetProperty("received").GetInt64());
        Assert.Equal(HttpStatusCode.OK, status);
        Attachment attachment = whole.Deserialize<Attachment>(DevJson.Options)!;
        Assert.Equal(("big.bin", 5L), (attachment.Name, attachment.Size));
        Assert.Equal([1, 2, 3, 4, 5], await client.GetByteArrayAsync($"{DevRoutes.Attachments}/{attachment.Id}"));
        Assert.Empty(Directory.GetFiles(rig.Folder, "*.part", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("outsider", 10, HttpStatusCode.NotFound)]
    [InlineData("developer", 101 * 1024 * 1024, HttpStatusCode.BadRequest)]
    public async Task APartOfAFileThatWouldNotBeTakenIsRefusedAtOnce(string user, long size, HttpStatusCode expected)
    {
        await using Rig rig = await Rig.Create(listen: true);
        rig.AddUser(user);
        using HttpClient client = Client(rig, user);

        (HttpStatusCode status, JsonElement answer) = await Post(client, $"{DevRoutes.Attachments}?suite={rig.SuiteId}&name=a.bin", 0, size, [1]);

        Assert.Equal(expected, status);
        Assert.NotEmpty(answer.GetProperty("error").GetString()!);
    }

    [Fact]
    public async Task UnfinishedFilesCountAgainstWhatThoseBelowDeveloperMayAttach()
    {
        await using Rig rig = await Rig.Create(listen: true);
        rig.AddUser("reporter");
        using HttpClient client = Client(rig, "reporter");
        long size = 90L * 1024 * 1024;

        // Two of these fit within the day's 200 MB, and a third does not.
        List<HttpStatusCode> answered = [];
        foreach (string name in (string[])["a.bin", "b.bin", "c.bin"])
        {
            using HttpResponseMessage response = await client.PostAsync(
                $"{DevRoutes.Attachments}?suite={rig.SuiteId}&name={name}&upload={new string(name[0], 32)}&offset=0&size={size}",
                new ByteArrayContent([1]));
            answered.Add(response.StatusCode);
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.BadRequest], answered);
    }

    [Fact]
    public async Task ARunnersFileSentInPartsEndsUpWholeAmongItsWork()
    {
        await using Rig rig = await Rig.Create(listen: true);
        PairingCode code = await rig.Send("developer", new CreatePairing());
        using HttpClient runner = new() { BaseAddress = new(rig.App.Urls.First() + "/") };
        using HttpResponseMessage pairing = await runner.PostAsync(
            DevRoutes.Runner + nameof(PairRunner),
            JsonContent.Create(new PairRunner { Code = code.Code, MachineId = "developer", ComputerName = "pc", Platform = "linux", IsIsolationReady = true }, options: DevJson.Options));
        PairResult paired = (await pairing.Content.ReadFromJsonAsync<PairResult>(DevJson.Options))!;
        runner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", paired.Token);
        string engine = await new RunnerRig(rig, paired.ComputerId).Engine("developer");
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", Role = Role.Host });
        string agent = await rig.AddAgent("Mine", "developer", [[engine]], false);
        string change = await rig.Report();
        await rig.Send("developer", new SetAgent { ChangeId = change, AgentId = agent });
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        using HttpResponseMessage polling = await runner.PostAsync(
            DevRoutes.Runner + nameof(PollJobs),
            JsonContent.Create(new PollJobs { Version = rig.RunnerVersion, IsIsolationReady = true }, options: DevJson.Options));
        RunnerJob job = (await polling.Content.ReadFromJsonAsync<RunnerJobs>(DevJson.Options))!.Jobs.Single(item => item.Kind == RunnerJobKind.Work);
        string path = $"{DevRoutes.RunnerUpload}{job.Id}?name=big.bin";

        (_, JsonElement first) = await Post(runner, path, 0, 4, [1, 2]);
        (HttpStatusCode status, _) = await Post(runner, path, 2, 4, [3, 4]);
        using HttpResponseMessage whole = await runner.PostAsync($"{DevRoutes.RunnerUpload}{job.Id}?name=small.bin", new ByteArrayContent([5]));
        (HttpStatusCode escaping, _) = await Post(runner, $"{DevRoutes.RunnerUpload}{job.Id}?name=..%2Fevil", 0, 1, [1]);
        (HttpStatusCode huge, _) = await Post(runner, path, 0, 3L * 1024 * 1024 * 1024, [1]);

        Assert.Equal(2, first.GetProperty("received").GetInt64());
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(HttpStatusCode.BadRequest, escaping);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, huge);
        string taken = Assert.Single(Directory.GetFiles(rig.Folder, "big.bin", SearchOption.AllDirectories));
        Assert.Equal([1, 2, 3, 4], await File.ReadAllBytesAsync(taken));

        // One sent in parts ends up where one sent at once does, and nothing else is left of it.
        string small = Assert.Single(Directory.GetFiles(rig.Folder, "small.bin", SearchOption.AllDirectories));
        Assert.Equal(Path.GetDirectoryName(small), Path.GetDirectoryName(taken));
        Assert.Empty(Directory.GetFiles(rig.Folder, "*.part", SearchOption.AllDirectories));
    }
}
