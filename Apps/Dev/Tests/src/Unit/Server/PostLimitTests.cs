namespace Markwardt.Portal.Dev.Tests;

public sealed class PostLimitTests
{
    private static readonly string theirs = "address-one";
    private static readonly string elsewhere = "address-two";

    private static async Task<Rig> Open(int reports = 2, int comments = 1)
    {
        Rig rig = await Rig.Create();
        await rig.Send("owner", new SaveSuiteSettings
        {
            SuiteId = rig.SuiteId,
            Name = "Suite",
            Visibility = Visibility.Open,
            Source = Source.Developers,
            ReportLimit = reports,
            CommentLimit = comments,
            StatusMinutes = 5,
        });
        rig.AddUser("second");
        return rig;
    }

    private static Task<IdResult> Report(Rig rig, string user, string address, string? product = null)
        => rig.From(user, address, new SendReport { ProductId = product ?? rig.ProductId, Discussion = "Broken." });

    [Fact]
    public async Task TheyStartAtFiveReportsAndTwentyComments()
    {
        await using Rig rig = await Rig.Create();

        SuiteSettings settings = await rig.Send("owner", new GetSuiteSettings { SuiteId = rig.SuiteId });

        Assert.Equal((5, 20), (settings.ReportLimit, settings.CommentLimit));
    }

    [Fact]
    public async Task ReportsByThoseWithNoRoleAreCountedByAccountAndByAddressForADay()
    {
        await using Rig rig = await Open();
        await Report(rig, "outsider", theirs);
        await Report(rig, "outsider", theirs);

        await Assert.ThrowsAsync<DevException>(() => Report(rig, "outsider", elsewhere));
        await Assert.ThrowsAsync<DevException>(() => Report(rig, "second", theirs));
        await Report(rig, "second", elsewhere);

        rig.Time.Pass(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));
        await Report(rig, "outsider", theirs);
    }

    [Fact]
    public async Task CommentsAreCountedApartFromReports()
    {
        await using Rig rig = await Open();
        string change = (await Report(rig, "outsider", theirs)).Id;
        await rig.From("outsider", theirs, new AddComment { ChangeId = change, Text = "One." });

        await Assert.ThrowsAsync<DevException>(() => rig.From("outsider", theirs, new AddComment { ChangeId = change, Text = "Two." }));

        await Report(rig, "outsider", theirs);
    }

    [Fact]
    public async Task ThoseWithARoleHaveNoLimit()
    {
        await using Rig rig = await Open(reports: 1);

        for (int index = 0; index < 3; index++)
        {
            await Report(rig, "reporter", theirs);
        }
    }

    [Fact]
    public async Task NoLimitIsNone()
    {
        await using Rig rig = await Open(reports: -1);

        for (int index = 0; index < 8; index++)
        {
            await Report(rig, "outsider", theirs);
        }
    }

    [Fact]
    public async Task AProductWithItsOwnLimitsIsCountedByItself()
    {
        await using Rig rig = await Open(reports: 1);
        string other = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Other", Kind = ProductKind.Rolling })).Id;
        await rig.Send("owner", new SetProductAccess { ProductId = other, ReportLimit = 2 });

        await Report(rig, "outsider", theirs);
        await Report(rig, "outsider", theirs, other);
        await Report(rig, "outsider", theirs, other);

        await Assert.ThrowsAsync<DevException>(() => Report(rig, "outsider", theirs));
        await Assert.ThrowsAsync<DevException>(() => Report(rig, "outsider", theirs, other));
    }
}
