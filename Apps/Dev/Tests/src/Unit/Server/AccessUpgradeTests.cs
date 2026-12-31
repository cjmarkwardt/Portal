namespace Markwardt.Portal.Dev.Tests;

public sealed class AccessUpgradeTests
{
    [Fact]
    public async Task ASuiteFromBeforeRolesWereFixedIsCarriedOverWhenLoaded()
    {
        await using Rig rig = await Rig.Create();
        string other = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Other", Kind = ProductKind.Rolling })).Id;
        await rig.Store.Run(() =>
        {
            SuiteState suite = rig.Store.Suite(rig.SuiteId)!;
            SuiteData data = suite.Data;
            data.AccessVersion = 0;
            data.Roles = [new() { Id = "r", Name = "Reporter" }, new() { Id = "t", Name = "Tester" }, new() { Id = "d", Name = "Developer" },
                new() { Id = "m", Name = "Manager" }, new() { Id = "s", Name = "Side", IsSide = true }];
            data.Ticks = ["r|download", "d|see-files", "m|see-files"];
            data.Members = new()
            {
                ["owner"] = new() { RoleId = "owner" },
                ["reporter"] = new() { RoleId = "r" },
                ["developer"] = new() { RoleId = "t" },
                ["manager"] = new() { RoleId = "m" },
                ["outsider"] = new() { RoleId = "signed-in" },
            };
            data.Invites.Add(new() { Id = "link", RoleId = "d", MakerId = "owner" });
            suite.Products.Find(rig.ProductId)!.Cells = new() { ["r|see-files"] = "Enabled", ["anyone|download"] = "Enabled" };
            suite.Products.Find(other)!.Cells = new() { ["d|see-files"] = "Disabled" };
        });
        rig.Invites.Add(new() { Id = "link", Url = "https://portal.test/link" });

        await rig.Restart();

        SuiteState loaded = await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!);
        Assert.Equal([Role.Owner, Role.Reporter, Role.Reporter, Role.Manager, Role.None],
            ((string[])["owner", "reporter", "developer", "manager", "outsider"]).Select(id => loaded.Data.Members[id].Role));
        Assert.Equal(Role.Developer, Assert.Single(loaded.Data.Invites).Role);
        Assert.Equal((Source.Developers, Visibility.Private), (loaded.Data.Source, loaded.Data.Visibility));
        ProductData app = loaded.Products.Find(rig.ProductId)!;
        Assert.Equal((Source.Members, Visibility.Public), (app.Source!.Value, app.Visibility!.Value));
        ProductData closed = loaded.Products.Find(other)!;
        Assert.Equal((null, null), (closed.Source, closed.Visibility));
        Assert.Equal(loaded.Data.Members.Keys.Order(), loaded.Data.TrackerIds.Order());
    }
}
