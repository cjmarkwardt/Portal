namespace Markwardt.Portal;

/// <summary>
/// The mail server, a test of it and what was sent.
/// </summary>
internal sealed class MailAdminApi(IMailService mail) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/_portal/admin/mail", Show);
        endpoints.MapPost("/_portal/admin/mail", Save);
        endpoints.MapPost("/_portal/admin/mail/test", Test);
        endpoints.MapPost("/_portal/admin/mail/{id:long}/retry", Retry);
    }

    private async Task<MailView> Show(CancellationToken cancellation)
    {
        MailSettings? saved = await mail.Settings(cancellation);
        MailSettings settings = saved ?? new MailSettings();
        return new MailView
        {
            IsSetUp = saved is not null,
            Server = new MailServer
            {
                Host = settings.Host,
                Port = settings.Port,
                Security = settings.Security,
                User = settings.User,
                HasPassword = settings.Password.Length > 0,
                From = settings.FromAddress,
                FromName = settings.FromName,
            },
            Recent =
            [
                .. (await mail.Recent(cancellation)).Select(entry => new MailRow
                {
                    Id = entry.Id,
                    Created = entry.Created,
                    To = entry.Mail.To,
                    Subject = entry.Mail.Subject,
                    Status = entry.Status,
                    Error = entry.Error,
                }),
            ],
        };
    }

    private async Task<IResult> Save(MailServer request, CancellationToken cancellation)
    {
        MailSettings? saved = await mail.Settings(cancellation);
        string host = request.Host.Trim();
        string password = request.Password ?? string.Empty;
        await mail.SaveSettings(
            new MailSettings
            {
                Host = host,
                Port = request.Port,
                Security = request.Security,
                User = request.User.Trim(),

                // A saved key is only reused for the same server, so that it cannot be sent to another one by editing the host.
                Password = password.Length > 0 ? password : saved is not null && saved.Host == host ? saved.Password : string.Empty,
                FromAddress = request.From.Trim(),
                FromName = request.FromName.Trim(),
            },
            cancellation);
        return Replies.Done("Saved.");
    }

    private async Task<IResult> Test(EmailRequest request, CancellationToken cancellation)
    {
        await mail.Test(request.Email, cancellation);
        return Replies.Done("Test sent.");
    }

    private async Task<IResult> Retry(long id, CancellationToken cancellation)
    {
        await mail.Retry(id, cancellation);
        return Replies.Done("Queued again.");
    }
}
