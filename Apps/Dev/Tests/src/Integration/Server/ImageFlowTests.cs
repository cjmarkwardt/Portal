namespace Markwardt.Portal.Dev.Tests;

/// <summary>Images as the AI asks for them, from a real worker through two real runners to what stands in for OpenAI, and back.</summary>
public sealed class ImageFlowTests
{
    [Fact]
    public async Task AnImageIsMadeAndThenEditedOnTheRunnerOfTheImageEngine()
    {
        string root = Directory.CreateTempSubdirectory("devi-").FullName;
        try
        {
            await using ImageServer openAi = await ImageServer.Start();

            // Larger than one part, and than a message could be with four of them.
            openAi.Size = 4_500_000;
            await using LiveRig live = await LiveRig.Create();
            Rig rig = live.Rig;
            await using LiveRunner far = await LiveRunner.Start(rig, root, "owner", "far", openAi.OpenAi);
            string images = (await rig.Send("owner", new SaveImageEngine { RunnerId = far.Id, Engine = new() { Id = "", Name = "Pictures", ApiKey = "secret" } })).Id;
            string editor = await rig.AddAgent(rig.Named("Editor", [[live.EngineId]]) with { ImageEngineId = images, EditsImages = true, ImageQuality = "High" }, "owner");
            string maker = await rig.AddAgent(rig.Named("Maker", [[live.EngineId]]) with { ImageEngineId = images }, "owner");
            string change = await rig.Report(text: "Look around");
            await rig.Send("developer", new SetAgent { ChangeId = change, AgentId = editor });

            await live.Work(change, "image art/cat.png A cat\nedit art/cat.png art/hat.png Give it a hat\nimage art/cat.png Another\nrun sha256sum art/cat.png art/hat.png > sums.txt");

            string said = (await rig.Change(change)).Thread.Last(entry => entry.Kind == ThreadEntryKind.Summary).Text;
            Assert.Equal("Saved an image.\nSaved an image.\nart/cat.png is already there.", said);
            Assert.Equal(["generations", "edits"], openAi.Asked.Select(asked => asked.Kind));
            Assert.All(openAi.Asked, asked => Assert.Equal(("Bearer secret", "gpt-image-2.6-flare", "high"), (asked.Key, asked.Body.GetProperty("model").GetString(), asked.Body.GetProperty("quality").GetString())));
            Assert.Equal(openAi.Images[0], Convert.FromBase64String(openAi.Asked[1].Body.GetProperty("images")[0].GetProperty("image_url").GetString()!.Split(',')[1]));
            Assert.Equal(openAi.Images.Select(image => Convert.ToHexStringLower(SHA256.HashData(image))), (await live.Read("sums.txt", change))!.Trim().Split('\n').Select(line => line.Split(' ')[0]));
            Assert.Equal(2, (await rig.Send("owner", new GetRunners())).Runners.SelectMany(runner => runner.ImageEngines).Single().Engine.Used);
            Assert.Empty(Directory.EnumerateFiles(rig.Folder, "made-*", SearchOption.AllDirectories));

            await rig.Send("developer", new SetAgent { ChangeId = change, AgentId = maker });
            await live.Work(change, "edit art/cat.png art/bow.png Give it a bow");

            Assert.Equal("That cannot be done with images.", (await rig.Change(change)).Thread.Last(entry => entry.Kind == ThreadEntryKind.Summary).Text);
            Assert.Equal(2, openAi.Asked.Count);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task TheFilesAreOnlyTakenFromARunnerThatMaySendThemAndOnlyImagesOfAFittingSize()
    {
        await using Rig rig = await Rig.Create(listen: true);
        string images = (await rig.Send("owner", new SaveImageEngine { RunnerId = rig.Runner.Id, Engine = new() { Id = "", Name = "Pictures", ApiKey = "key" } })).Id;
        string agent = await rig.AddAgent(rig.Named("Editor", [[rig.EngineId]]) with { ImageEngineId = images, EditsImages = true }, "owner");
        string change = await rig.Report();
        await rig.Send("developer", new SetAgent { ChangeId = change, AgentId = agent });
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Draw." });
        string job = rig.Job(change).JobId;
        RunnerRig stranger = await RunnerRig.Register(rig, "manager", "Strange");
        await rig.Store.Run(() =>
        {
            rig.Store.Global.Runners.Find(rig.Runner.Id)!.TokenHash = Ids.Hash("right");
            rig.Store.Global.Runners.Find(stranger.Id)!.TokenHash = Ids.Hash("strange");
        });
        string request = new('a', 32);
        byte[] image = [.. ImageServer.Png, 1, 2, 3, 4];

        async Task<HttpStatusCode> Post(string? token, string name, byte[] content, long? size = null)
        {
            using HttpClient client = new() { BaseAddress = new(rig.App.Urls.First() + "/") };
            client.DefaultRequestHeaders.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
            using HttpResponseMessage response = await client.PostAsync($"{DevRoutes.RunnerImage}{job}/{request}/{name}?upload={Guid.NewGuid():N}&offset=0&size={size ?? content.Length}", new ByteArrayContent(content));
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.Unauthorized, await Post(null, "given-0", image));
        Assert.Equal(HttpStatusCode.NotFound, await Post("strange", "given-0", image));
        Assert.Equal(HttpStatusCode.NotFound, await Post("right", "made-0", image));
        Assert.Equal(HttpStatusCode.NotFound, await Post("right", "other", image));
        Assert.Equal(HttpStatusCode.BadRequest, await Post("right", "given-0", "Not an image at all"u8.ToArray()));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, await Post("right", "given-0", image, ImageFiles.LargestGiven + 1));
        Assert.Equal(HttpStatusCode.OK, await Post("right", "given-0", image));
        Assert.Equal(image, await File.ReadAllBytesAsync(Assert.Single(Directory.GetFiles(rig.Folder, "given-0", SearchOption.AllDirectories))));
    }
}
