namespace Markwardt.Portal.Dev.Tests;

public sealed class DictationTests
{
    [Theory]
    [InlineData("developer", null, null, true)]
    [InlineData("manager", null, null, true)]
    [InlineData("owner", null, null, true)]
    [InlineData("reporter", null, null, false)]
    [InlineData("outsider", null, null, false)]
    [InlineData("reporter", Role.Developer, null, true)]
    [InlineData("developer", Role.Reporter, null, false)]
    [InlineData("manager", null, Role.Developer, true)]
    [InlineData("developer", null, Role.Reporter, false)]
    public async Task OnlyDevelopersAndHigherOfTheProductDictate(string user, Role? onProduct, Role? viewedAs, bool allowed)
    {
        await using Rig rig = await Rig.Create(listen: true);
        rig.Worker.Answers[typeof(Transcribe)] = _ => new TextResult { Text = "Spoken." };
        if (onProduct is { } own)
        {
            await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = user, ProductId = rig.ProductId, Role = own });
        }

        using HttpClient client = new() { BaseAddress = new(rig.App.Urls.First() + "/") };
        client.DefaultRequestHeaders.Add("X-Test-User", user);
        client.DefaultRequestHeaders.Add("X-Dev", "1");
        if (viewedAs is { } role)
        {
            client.DefaultRequestHeaders.Add("Cookie", $"{DevRoutes.AssumptionCookie}={new Assumption { UserId = user, SuiteId = rig.SuiteId, Role = role }.Write()}");
        }

        using HttpResponseMessage response = await client.PostAsync($"{DevRoutes.Dictation}?suite={rig.SuiteId}&product={rig.ProductId}", new ByteArrayContent([1, 2, 3]));

        Assert.Equal(allowed, response.IsSuccessStatusCode);
        Assert.Equal(allowed ? 1 : 0, rig.Worker.Of<Transcribe>().Count);
    }

    [Theory]
    [InlineData("developer", true)]
    [InlineData("reporter", false)]
    public async Task ThePagesAreToldWhoMayDictate(string user, bool allowed)
    {
        await using Rig rig = await Rig.Create();

        ProductView product = await rig.Send(user, new GetProduct { ProductId = rig.ProductId });
        ReportOptions options = await rig.Send(user, new GetReportOptions { ProductId = rig.ProductId });

        Assert.Equal(allowed, product.Can.Contains(PermissionKeys.Dictate));
        Assert.Equal(allowed, options.CanDictate);
    }

    [Fact]
    public async Task WhatTheServerLacksIsToldToThoseWhoMakeSuites()
    {
        await using Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(CheckHost)] = _ => new TextResult { Text = "Dev needs git-lfs." };

        TextResult problem = await rig.Send("owner", new GetHostProblem());

        Assert.Equal("Dev needs git-lfs.", problem.Text);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new GetHostProblem()));
    }
}
