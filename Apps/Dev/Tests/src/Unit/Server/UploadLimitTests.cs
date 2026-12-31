namespace Markwardt.Portal.Dev.Tests;

public sealed class UploadLimitTests
{
    private static readonly int half = 600 * 1024;

    private static async Task<Rig> Create()
    {
        Rig rig = await Rig.Create();
        rig.Settings["Settings:daily-upload-mb"] = "1";
        rig.Settings["Settings:weekly-upload-mb"] = "2";
        await rig.Restart();
        return rig;
    }

    private static Caller Caller(PortalUser user, string? address)
        => new() { User = user, AppUrl = Rig.AppUrl, PortalUrl = "https://portal.test/", Address = address };

    private static async Task<Attachment> Upload(Rig rig, string user, int size, string? address = null)
    {
        using MemoryStream content = new(new byte[size]);
        return await rig.Get<IAttachments>().Upload(rig.SuiteId, "file.bin", content, Caller(rig.AddUser(user), address));
    }

    private static Task<int> Held(Rig rig)
        => rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Attachments.Count());

    [Fact]
    public async Task ThoseBelowDeveloperAttachNoMoreThanTheDaysLimit()
    {
        await using Rig rig = await Create();
        await Upload(rig, "reporter", half);

        await Assert.ThrowsAsync<DevException>(() => Upload(rig, "reporter", half));
        await Upload(rig, "developer", half);
        await Upload(rig, "developer", half);
        await Upload(rig, "developer", half);

        Assert.Equal(4, await Held(rig));
    }

    [Fact]
    public async Task TheAddressCountsTooAndDeletingGivesNothingBack()
    {
        await using Rig rig = await Create();
        rig.AddUser("second");
        await rig.Send("owner", new AddMember { SuiteId = rig.SuiteId, UserId = "second", Role = Role.Reporter });
        Attachment first = await Upload(rig, "reporter", half, "address");
        await rig.Send("reporter", new DiscardAttachment { AttachmentId = first.Id });

        await Assert.ThrowsAsync<DevException>(() => Upload(rig, "second", half, "address"));
        await Assert.ThrowsAsync<DevException>(() => Upload(rig, "reporter", half, "other"));
        await Upload(rig, "second", half, "other");
    }

    [Fact]
    public async Task TheWeeksLimitHoldsOnceTheDaysHasPassed()
    {
        await using Rig rig = await Create();
        for (int day = 0; day < 3; day++)
        {
            await Upload(rig, "reporter", half);
            rig.Time.Pass(TimeSpan.FromDays(1.1));
        }

        await Assert.ThrowsAsync<DevException>(() => Upload(rig, "reporter", half));
        rig.Time.Pass(TimeSpan.FromDays(7));
        await Upload(rig, "reporter", half);
    }

    [Fact]
    public async Task AFileTakenOffBeforeSendingIsDeletedAtOnceAndOnlyByItsUploader()
    {
        await using Rig rig = await Rig.Create();
        Attachment file = await Upload(rig, "reporter", 3);

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new DiscardAttachment { AttachmentId = file.Id }));
        await rig.Send("reporter", new DiscardAttachment { AttachmentId = file.Id });

        Assert.Equal(0, await Held(rig));
    }

    [Fact]
    public async Task OneLeftBehindGoesWithinADayAndOneInUseStays()
    {
        await using Rig rig = await Rig.Create();
        Attachment sent = await Upload(rig, "reporter", 3);
        await Upload(rig, "reporter", 3);
        await rig.Send("reporter", new SendReport { ProductId = rig.ProductId, Discussion = "Broken.", DiscussionAttachmentIds = [sent.Id] });
        await rig.Send("reporter", new DiscardAttachment { AttachmentId = sent.Id });

        await rig.Tick();
        Assert.Equal(2, await Held(rig));
        rig.Time.Pass(TimeSpan.FromHours(23.5));
        await rig.Tick();

        Assert.Equal(1, await Held(rig));
    }

    [Fact]
    public async Task OneNothingUsesAnyMoreGoesAtTheNextLook()
    {
        await using Rig rig = await Rig.Create();
        Attachment file = await Upload(rig, "developer", 3);
        string change = await rig.Report();
        await rig.Send("developer", new AddComment { ChangeId = change, Text = "Look.", AttachmentIds = [file.Id] });
        await rig.Tick();

        await rig.Send("developer", new DeleteComment { ChangeId = change, CommentId = (await rig.Change(change)).Comments[0].Id });
        await rig.Tick();

        Assert.Equal(0, await Held(rig));
    }
}
