namespace Markwardt.Portal.Tests.Unit;

public sealed class MailServiceTests
{
    private readonly Mock<IMailStore> store = new();
    private readonly Mock<ISettingsStore> settings = new();
    private readonly Mock<IMailTransport> transport = new();
    private readonly MailService service;

    public MailServiceTests()
        => service = new(store.Object, settings.Object, transport.Object, NullLogger<MailService>.Instance);

    [Theory]
    [InlineData("bad", null, "Hi", "body")]
    [InlineData("a@b.com", "bad", "Hi", "body")]
    [InlineData("a@b.com", null, "Hi\r\nBcc: x@y.com", "body")]
    [InlineData("a@b.com", null, "Hi", null)]
    public async Task BadMessagesAreRefused(string to, string? replyTo, string subject, string? text)
    {
        await Assert.ThrowsAsync<PortalException>(() => service.Queue(new OutgoingMail { To = to, ReplyTo = replyTo, Subject = subject, Text = text }));
        store.Verify(s => s.Add(It.IsAny<OutgoingMail>(), default), Times.Never);
    }

    [Fact]
    public async Task MailWaitsUntilMailIsSetUp()
    {
        Due(attempts: 3);

        await service.Deliver();

        store.Verify(s => s.Update(7, "queued", 3, TimeSpan.FromMinutes(5), "Mail is not set up.", default));
    }

    [Fact]
    public async Task DeliveredMailUsesTheSenderOfTheApp()
    {
        SetUp();
        Due(attempts: 0);

        await service.Deliver();

        transport.Verify(t => t.Send(It.IsAny<MailSettings>(), It.Is<MimeKit.MimeMessage>(message => message.From.ToString().Contains("Notes") && message.From.ToString().Contains("portal@example.test")), default));
        store.Verify(s => s.Update(7, "sent", 1, TimeSpan.Zero, null, default));
    }

    [Theory]
    [InlineData(0, "queued", 30)]
    [InlineData(3, "queued", 240)]
    [InlineData(11, "failed", 21600)]
    public async Task FailuresAreRetriedWithGrowingPauses(int attempts, string status, int seconds)
    {
        SetUp();
        Due(attempts);
        transport.Setup(t => t.Send(It.IsAny<MailSettings>(), It.IsAny<MimeKit.MimeMessage>(), default)).ThrowsAsync(new IOException("down"));

        await service.Deliver();

        store.Verify(s => s.Update(7, status, attempts + 1, TimeSpan.FromSeconds(seconds), "down", default));
    }

    [Fact]
    public async Task ARefusedRecipientIsNotRetried()
    {
        SetUp();
        Due(attempts: 0);
        transport.Setup(t => t.Send(It.IsAny<MailSettings>(), It.IsAny<MimeKit.MimeMessage>(), default))
            .ThrowsAsync(new MailKit.Net.Smtp.SmtpCommandException(MailKit.Net.Smtp.SmtpErrorCode.RecipientNotAccepted, MailKit.Net.Smtp.SmtpStatusCode.MailboxUnavailable, "no such box"));

        await service.Deliver();

        store.Verify(s => s.Update(7, "failed", 1, It.IsAny<TimeSpan>(), "no such box", default));
    }

    [Fact]
    public async Task TheTestMessageReportsProblemsAtOnce()
    {
        await Assert.ThrowsAsync<PortalException>(() => service.Test("a@b.com"));
        SetUp();
        await Assert.ThrowsAsync<PortalException>(() => service.Test("bad"));
        transport.Setup(t => t.Send(It.IsAny<MailSettings>(), It.IsAny<MimeKit.MimeMessage>(), default)).ThrowsAsync(new IOException("down"));
        PortalException failure = await Assert.ThrowsAsync<PortalException>(() => service.Test("a@b.com"));
        Assert.Contains("down", failure.Message);
    }

    [Fact]
    public async Task SettingsAreChecked()
    {
        await Assert.ThrowsAsync<PortalException>(() => service.SaveSettings(new MailSettings()));
        await service.SaveSettings(new MailSettings { FromAddress = "portal@example.test" });
        settings.Verify(s => s.Set("mail", It.Is<string>(json => json.Contains("smtp.resend.com")), default));
    }

    private void SetUp()
        => settings.Setup(s => s.Get("mail", default)).ReturnsAsync(JsonSerializer.Serialize(new MailSettings { FromAddress = "portal@example.test" }));

    private void Due(int attempts)
        => store.Setup(s => s.Due(20, default)).ReturnsAsync([new MailEntry { Id = 7, Attempts = attempts, Status = "queued", Mail = new OutgoingMail { To = "a@b.com", Subject = "s", Text = "t", SenderName = "Notes" } }]);
}
