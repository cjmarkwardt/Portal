namespace Markwardt.Portal.Tests.Integration;

/// <summary>
/// What an attacker on the internet would try.
/// </summary>
public sealed class SecurityTests : IDisposable
{
    private readonly TempFolder drive = new();
    private readonly TestFileTree tree = new();

    [Fact]
    public async Task GuessesMadeAllAtOnceCountAsOnesMadeInTurn()
    {
        await using TestPortal portal = await TestPortal.Start();
        await portal.Account("kim@example.test");
        using Browser attacker = portal.Browser();

        (HttpStatusCode Status, string Body)[] answers = await Task.WhenAll(Enumerable.Range(0, 40)
            .Select(attempt => attacker.Call($"{portal.Url}/_portal/session", new SignInRequest { Email = "kim@example.test", Password = $"wrong password {attempt}" })));

        Assert.InRange(answers.Count(answer => answer.Body.Contains("is wrong", StringComparison.Ordinal)), 1, 5);
    }

    [Fact]
    public async Task ResetRequestsOfOneIpv6NetworkCountTogether()
    {
        await using TestPortal portal = await TestPortal.Start();
        await portal.SetUpMail();
        for (int account = 0; account < 34; account++)
        {
            await portal.Account($"user{account}@example.test");
        }

        using Browser attacker = portal.Browser();
        for (int account = 0; account < 34; account++)
        {
            using HttpRequestMessage request = new(HttpMethod.Post, $"{portal.Url}/_portal/forgot");
            request.Content = JsonContent.Create(new EmailRequest { Email = $"user{account}@example.test" });
            request.Headers.Add("X-Portal", "1");
            request.Headers.Add("Origin", portal.Url);
            request.Headers.Add("CF-Connecting-IP", $"2001:db8:1:2::{account + 1:x}");
            await attacker.Send(request);
        }

        // The new codes one network may ask for in an hour.
        Assert.Equal(20, (await portal.Services.GetRequiredService<IMailService>().Recent()).Count);
    }

    [Fact]
    public async Task HowLongAnAnswerTakesDoesNotFollowFromWhetherThereIsAnAccount()
    {
        await using TestPortal portal = await TestPortal.Start();
        await portal.SetUpMail();
        await portal.Account("taken@example.test", "Taken");
        using Browser visitor = portal.Browser();
        TimeSpan floor = TimeSpan.FromMilliseconds(700);

        foreach (string email in (string[])["taken@example.test", "nobody@example.test"])
        {
            Stopwatch reset = Stopwatch.StartNew();
            await visitor.Do($"{portal.Url}/_portal/forgot", new EmailRequest { Email = email });
            Assert.True(reset.Elapsed >= floor, $"Reset for {email} took {reset.Elapsed}.");

            Stopwatch signUp = Stopwatch.StartNew();
            await visitor.Do($"{portal.Url}/_portal/signup", new SignUpRequest { Name = email.Split('@')[0] + " new", Email = email, Password = portal.Password });
            Assert.True(signUp.Elapsed >= floor, $"Sign-up for {email} took {signUp.Elapsed}.");
        }
    }

    [Theory]
    [InlineData("//api/admin/users")]
    [InlineData("/_portal//admin/users")]
    [InlineData("/_portal/admin%2Fusers")]
    [InlineData("/%2Fapi/admin/users")]
    [InlineData("/API/ADMIN/USERS/")]
    [InlineData("/_portal/signup/../admin/users")]
    public async Task NoOtherSpellingOfAnAddressGetsAroundTheChecks(string path)
    {
        await using TestPortal portal = await TestPortal.Start();
        await portal.Account("kim@example.test");
        using Browser kim = await portal.SignedIn("kim@example.test");

        (_, string body) = await kim.Call($"{portal.Url}{path}");

        Assert.DoesNotContain("kim@example.test", body);
    }

    [Theory]
    [InlineData("victim(one)@example.test")]
    [InlineData("victim@example.test(two)")]
    [InlineData("victim@(three)example.test")]
    public void AMailboxCannotBeSpelledAsManyAddresses(string address)
        => Assert.False(EmailAddress.IsValid(address));

    [Theory]
    [InlineData("\u180B")]
    [InlineData("\u180C")]
    [InlineData("\u180D")]
    [InlineData("\u180F")]
    public void ANameCannotHoldWhatDoesNotShow(string hidden)
        => Assert.Throws<PortalException>(() => PersonName.Of($"Kim{hidden}"));

    [Fact]
    public async Task DataMovedBackIsNotDeletedAsTheOldCopyOfAnEarlierMove()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures(), also: services => services.AddSingleton<IFileTree>(tree).AddSingleton<IDrives>(new TestDrives()));
        using Browser admin = await portal.Admin();
        string space = await portal.Space(admin, "Drive", drive.File("space"));
        string from = portal.Spaces.Folder(new("fixture", "files", "one"))!;
        await File.WriteAllTextAsync(Path.Combine(from, "data"), "kept");
        await portal.Maintain(admin, true);

        // The old copy stays for now, the admin clears it away and then moves the data back.
        tree.KeepsOld = true;
        await portal.Assign(admin, "fixture", "files", space);
        await portal.Mover.Wait();
        tree.KeepsOld = false;
        Directory.Delete(from, true);
        Assert.False((await portal.Assign(admin, "fixture", "files", PortalData.DefaultSpace)).IsError);
        await portal.Mover.Wait();
        await portal.Restart();

        Assert.Equal(from, portal.Spaces.Folder(new("fixture", "files", "one")));
        Assert.Equal("kept", await File.ReadAllTextAsync(Path.Combine(from, "data")));
    }

    public void Dispose()
        => drive.Dispose();
}
