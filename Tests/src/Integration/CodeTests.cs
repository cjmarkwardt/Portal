namespace Markwardt.Portal.Tests.Integration;

/// <summary>
/// The mailed codes as they are stored, on a database of their own.
/// </summary>
public sealed class CodeTests : IAsyncLifetime
{
    private readonly TempFolder folder = new();
    private readonly FakeTime time = new();
    private readonly Mock<ICodeLimits> limits = new();
    private Database database = null!;
    private Codes codes = null!;

    public async Task InitializeAsync()
    {
        limits.Setup(l => l.TakeNew(It.IsAny<string>(), It.IsAny<string>())).Returns(true);
        limits.Setup(l => l.TakeTry(It.IsAny<string>(), It.IsAny<string>())).Returns(true);
        database = new Database(folder.File("portal.db"));
        await database.Initialize();
        codes = new(database, limits.Object, time);
    }

    public Task DisposeAsync()
    {
        folder.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task OnlyHashesAreStoredAndACodeWorksOnce()
    {
        IssuedCode issued = await Issue(new CodeSubject { UserId = "u1" });

        Assert.Matches("^[0-9]{6}$", issued.Code);
        IReadOnlyList<string> stored = await database.Query("SELECT id || ' ' || account || ' ' || hash FROM codes", row => row.GetString(0));
        Assert.DoesNotContain(issued.Secret, Assert.Single(stored));
        Assert.DoesNotContain(issued.Code, stored[0].Split(' '));
        Assert.DoesNotContain("kim", stored[0]);

        Assert.Equal("u1", (await Take(issued.Secret, issued.Code)).UserId);
        await Refused("no longer works", issued.Secret, issued.Code);
    }

    [Fact]
    public async Task ItTakesTheSecretOfTheBrowserThatAskedAndItsPurpose()
    {
        IssuedCode issued = await Issue(new CodeSubject { UserId = "u1" });

        await Refused("no longer works", null, issued.Code);
        await Refused("no longer works", "another browser", issued.Code);
        await Assert.ThrowsAsync<PortalException>(() => codes.Take(CodePurpose.Register, issued.Secret, issued.Code, "1.1.1.1"));
        Assert.Equal("u1", (await Take(issued.Secret, issued.Code)).UserId);
    }

    [Fact]
    public async Task ItLastsTenMinutesAndFiveTries()
    {
        IssuedCode late = await Issue(new CodeSubject { UserId = "u1" });
        time.Advance(TimeSpan.FromMinutes(10));
        await Refused("no longer works", late.Secret, late.Code);

        IssuedCode tried = await Issue(new CodeSubject { UserId = "u1" });
        for (int attempt = 0; attempt < 5; attempt++)
        {
            await Refused("wrong", tried.Secret, "not it");
        }

        await Refused("no longer works", tried.Secret, tried.Code);
    }

    [Fact]
    public async Task ANewOneEndsTheOneTheBrowserHad()
    {
        IssuedCode first = await Issue(new CodeSubject { UserId = "u1" });

        IssuedCode second = await codes.Issue(CodePurpose.Password, "kim", "1.1.1.1", first.Secret, new CodeSubject { UserId = "u1" });

        await Refused("no longer works", first.Secret, first.Code);
        Assert.Equal("u1", (await Take(second.Secret, second.Code)).UserId);
    }

    [Fact]
    public async Task OneThatNothingWasMailedForAnswersLikeAnyOther()
    {
        IssuedCode issued = await Issue(null);

        for (int attempt = 0; attempt < 5; attempt++)
        {
            await Refused("wrong", issued.Secret, issued.Code);
        }

        await Refused("no longer works", issued.Secret, issued.Code);
        limits.Verify(l => l.TakeTry(It.IsAny<string>(), "1.1.1.1"), Times.Exactly(5));
    }

    [Fact]
    public async Task ACodeOfALoginTakesThatLogin()
    {
        IssuedCode issued = await Issue(new CodeSubject { UserId = "u1", Email = "new@example.test", Session = "s1" });

        await Assert.ThrowsAsync<PortalException>(() => codes.Take(CodePurpose.Password, issued.Secret, issued.Code, "1.1.1.1", "s2"));
        CodeSubject taken = await codes.Take(CodePurpose.Password, issued.Secret, issued.Code, "1.1.1.1", "s1");

        Assert.Equal("new@example.test", taken.Email);
    }

    [Fact]
    public async Task LimitsRefuseNewCodesAndTries()
    {
        IssuedCode issued = await Issue(new CodeSubject { UserId = "u1" });
        limits.Setup(l => l.TakeNew(It.IsAny<string>(), It.IsAny<string>())).Returns(false);
        limits.Setup(l => l.TakeTry(It.IsAny<string>(), It.IsAny<string>())).Returns(false);

        await Assert.ThrowsAsync<PortalException>(() => Issue(null));
        await Refused("Too many tries", issued.Secret, issued.Code);
    }

    [Fact]
    public async Task TheCodesOfAnAccountEndWithIt()
    {
        IssuedCode issued = await Issue(new CodeSubject { UserId = "u1" });

        await codes.End("u1");

        // As one that nothing was mailed for answers, so that ending it tells nothing.
        await Refused("That code is wrong.", issued.Secret, issued.Code);
    }

    private Task<IssuedCode> Issue(CodeSubject? subject)
        => codes.Issue(CodePurpose.Password, "kim", "1.1.1.1", null, subject);

    private Task<CodeSubject> Take(string? secret, string code)
        => codes.Take(CodePurpose.Password, secret, code, "1.1.1.1");

    private async Task Refused(string saying, string? secret, string code)
        => Assert.Contains(saying, (await Assert.ThrowsAsync<PortalException>(() => Take(secret, code))).Message);
}
