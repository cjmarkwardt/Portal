namespace Markwardt.Portal.Dev.Tests;

public sealed class WorkspaceTests
{
    [Fact]
    public async Task WhoJoinsByAnInviteLinkGetsItsRole()
    {
        await using Rig rig = await Rig.Create();
        rig.Invites.Add(new() { Id = "link", Url = "https://portal.test/invite", Joined = ["outsider"] });
        string developer = await rig.Role("Developer");
        await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Data.Invites.Add(new() { Id = "link", MakerId = "owner", RoleId = developer }));

        await rig.Tick();

        MembersView members = await rig.Send("owner", new GetMembers { SuiteId = rig.SuiteId });
        Assert.Contains(members.Members, member => member.User.Id == "outsider" && member.RoleId == developer);
    }

    [Fact]
    public async Task ABackupKeepsTheRecordsAndTheWorkerIsAskedForTheRest()
    {
        await using Rig rig = await Rig.Create();

        await rig.Send("owner", new BackupNow { SuiteId = rig.SuiteId });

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

    [Fact]
    public void APushMessageCanBeReadWithTheSubscribersKey()
    {
        using ECDiffieHellman browser = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        ECParameters parameters = browser.ExportParameters(false);
        byte[] point = [4, .. parameters.Q.X!, .. parameters.Q.Y!];
        byte[] auth = RandomNumberGenerator.GetBytes(16);
        PushSender sender = new(TimeProvider.System);

        byte[] body = sender.Encrypt("hello"u8, Ids.Base64(point), Ids.Base64(auth)).ToArray();

        // What a browser does with an aes128gcm message.
        byte[] salt = body[..16];
        byte[] serverPoint = body[21..(21 + body[20])];
        using ECDiffieHellman server = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = serverPoint[1..33], Y = serverPoint[33..] } });
        byte[] shared = browser.DeriveKeyFromHmac(server.PublicKey, HashAlgorithmName.SHA256, auth);
        byte[] material = HMACSHA256.HashData(shared, (byte[])[.. "WebPush: info\0"u8, .. point, .. serverPoint, 1]);
        byte[] prk = HMACSHA256.HashData(salt, material);
        byte[] key = HMACSHA256.HashData(prk, (byte[])[.. "Content-Encoding: aes128gcm\0"u8, 1])[..16];
        byte[] nonce = HMACSHA256.HashData(prk, (byte[])[.. "Content-Encoding: nonce\0"u8, 1])[..12];
        byte[] cipher = body[(21 + body[20])..];
        byte[] plain = new byte[cipher.Length - 16];
        using AesGcm aes = new(key, 16);
        aes.Decrypt(nonce, cipher[..^16], cipher[^16..], plain);
        Assert.Equal("hello", Encoding.UTF8.GetString(plain[..^1]));
    }
}
