namespace Markwardt.Portal.Tests.Unit;

public sealed class SudoTests
{
    [Fact]
    public async Task ThePasswordIsAskedAgainAfterAWhile()
    {
        FakeTime time = new();
        Mock<ISessionStore> sessions = new();
        Mock<IPasswords> passwords = new();
        Mock<ILoginThrottle> throttle = new();
        passwords.Setup(p => p.Verify("hash", "right")).Returns(true);
        throttle.Setup(t => t.IsAllowed(It.IsAny<string>(), It.IsAny<string>())).Returns(true);
        Sudo sudo = new(sessions.Object, passwords.Object, throttle.Object, time);
        Session session = new() { Id = "s1", UserId = "u1", Confirmed = time.GetUtcNow() };

        await sudo.Require(Request(session, null));
        Assert.Empty(sudo.Field(Request(session, null)).Value);

        time.Advance(TimeSpan.FromMinutes(11));
        Assert.Contains("confirm_password", sudo.Field(Request(session, null)).Value);
        PortalException missing = await Assert.ThrowsAsync<PortalException>(() => sudo.Require(Request(session, "")));
        Assert.Contains("Enter your password", missing.Message);
        await Assert.ThrowsAsync<PortalException>(() => sudo.Require(Request(session, "wrong")));
        sessions.Verify(s => s.Confirm(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        await sudo.Require(Request(session, "right"));
        sessions.Verify(s => s.Confirm("s1", It.IsAny<CancellationToken>()));

        throttle.Setup(t => t.IsAllowed(It.IsAny<string>(), It.IsAny<string>())).Returns(false);
        await Assert.ThrowsAsync<PortalException>(() => sudo.Require(Request(session, "right")));
    }

    private HttpContext Request(Session session, string? password)
    {
        DefaultHttpContext context = new();
        context.Items[typeof(Viewer)] = new Viewer(Make.User(), session, new Access { IsAdmin = true });
        context.Request.ContentType = "application/x-www-form-urlencoded";
        context.Request.Form = new FormCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues> { ["confirm_password"] = password });
        return context;
    }
}
