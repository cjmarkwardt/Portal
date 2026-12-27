namespace Markwardt.Portal;

/// <summary>
/// What an administrator does with users and who may join.
/// </summary>
internal sealed class UserAdminApi(IAccountService accounts, IJoinService joins, IInviteService invites, IUserStore users, IRoleStore roles, IAppStore apps) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/admin/users", List);
        endpoints.MapPost("/api/admin/users", Invite);
        endpoints.MapPost("/api/admin/signup", Configure);
        endpoints.MapGet("/api/admin/users/{id}", Show);
        endpoints.MapPost("/api/admin/users/{id}/email", (string id, EmailRequest request, CancellationToken cancellation) => Change(accounts.SetEmail(id, request.Email, cancellation), "Email saved."));
        endpoints.MapPost("/api/admin/users/{id}/name", (string id, NameRequest request, CancellationToken cancellation) => Change(accounts.SetName(id, request.Name, false, cancellation), "Name saved."));
        endpoints.MapPost("/api/admin/users/{id}/roles", (string id, RolesRequest request, CancellationToken cancellation) => Change(accounts.SetRoles(id, request.Roles, cancellation), "Roles saved."));
        endpoints.MapPost("/api/admin/users/{id}/disable", (string id, CancellationToken cancellation) => Change(accounts.SetDisabled(id, true, cancellation), "Disabled."));
        endpoints.MapPost("/api/admin/users/{id}/enable", (string id, CancellationToken cancellation) => Change(accounts.SetDisabled(id, false, cancellation), "Enabled."));
        endpoints.MapPost("/api/admin/users/{id}/approve", (string id, CancellationToken cancellation) => Change(accounts.Approve(id, cancellation), "Approved."));
        endpoints.MapPost("/api/admin/users/{id}/verify", (string id, CancellationToken cancellation) => Change(accounts.SetVerified(id, true, cancellation), "Verified."));
        endpoints.MapPost("/api/admin/users/{id}/unverify", (string id, CancellationToken cancellation) => Change(accounts.SetVerified(id, false, cancellation), "Verification removed."));
        endpoints.MapPost("/api/admin/users/{id}/link", SendLink);
        endpoints.MapPost("/api/admin/users/{id}/delete", Delete);
        endpoints.MapGet("/api/admin/invites", Invites);
        endpoints.MapPost("/api/admin/invites", CreateInvite);
        endpoints.MapPost("/api/admin/invites/{id}/revoke", (string id, CancellationToken cancellation) => Change(invites.Revoke(id, null, cancellation), "Revoked."));
    }

    private async Task<UsersView> List(CancellationToken cancellation)
    {
        List<UserRow> rows = [];
        foreach (User user in await users.List(cancellation))
        {
            string held = string.Join(", ", (await users.Roles(user.Id, cancellation)).Select(role => role.Name));
            rows.Add(new UserRow { Id = user.Id, Email = user.Email, Name = user.Name, Roles = held, State = State(user), IsVerified = user.IsVerified });
        }

        SignUpSettings signUp = await joins.Settings(cancellation);
        return new UsersView { Users = rows, Roles = await Roles(cancellation), SignUp = new SignUpView { IsOpen = signUp.IsOpen, NeedsApproval = signUp.NeedsApproval } };
    }

    // The link is shown once, for passing on by hand when mail is not set up or does not arrive.
    private async Task<IResult> Invite(UserInviteRequest request, CancellationToken cancellation)
    {
        string link = await accounts.Invite(request.Email, request.Roles, request.Name, cancellation);
        return Replies.Done($"Link for {request.Email.Trim()}:", link: link);
    }

    private async Task<IResult> Configure(SignUpView request, CancellationToken cancellation)
    {
        await joins.Configure(new SignUpSettings { IsOpen = request.IsOpen, NeedsApproval = request.NeedsApproval }, cancellation);
        return Replies.Done("Saved.");
    }

    private async Task<IResult> Show(string id, CancellationToken cancellation)
        => await users.Find(id, cancellation) is { } user
            ? Results.Json(new UserView
            {
                Id = user.Id,
                Email = user.Email,
                Name = user.Name,
                State = State(user),
                IsVerified = user.IsVerified,
                IsPending = user.IsPending && user.PasswordHash is not null,
                IsDisabled = user.IsDisabled,
                HasPassword = user.PasswordHash is not null,
                Roles = [.. (await users.Roles(user.Id, cancellation)).Select(role => role.Id)],
                AllRoles = await Roles(cancellation),
            })
            : Replies.Refused("That account does not exist.", StatusCodes.Status404NotFound);

    private async Task<IResult> Change(Task change, string done)
    {
        await change;
        return Replies.Done(done);
    }

    private async Task<IResult> SendLink(string id, CancellationToken cancellation)
    {
        string link = await accounts.SendLink(id, cancellation);
        return Replies.Done($"Link for {(await users.Find(id, cancellation))!.Email}:", link: link);
    }

    private async Task<IResult> Delete(string id, CancellationToken cancellation)
    {
        await accounts.Delete(id, cancellation);
        return Replies.Done("Deleted.", url: "/admin/users");
    }

    private async Task<IReadOnlyList<InviteRow>> Invites(CancellationToken cancellation)
    {
        ILookup<string, string> joined = await invites.Joined(cancellation);
        Dictionary<string, string> names = (await users.List(cancellation)).ToDictionary(user => user.Id, user => user.Display);
        Dictionary<string, string> modules = (await apps.List(cancellation)).ToDictionary(app => app.Id, app => app.Manifest.Name);
        return
        [
            .. (await invites.List(cancellation)).Select(invite => new InviteRow
            {
                Id = invite.Id,
                Url = invites.Url(invite),
                Module = invite.AppId is null ? null : modules.GetValueOrDefault(invite.AppId, invite.AppId),
                UsesLeft = invite.UsesLeft,
                Expires = invite.Expires,
                NeedsApproval = invite.NeedsApproval,
                AllowsSignUp = invite.AllowsSignUp,
                Joined = [.. joined[invite.Id].Select(user => names.GetValueOrDefault(user, user))],
            }),
        ];
    }

    private async Task<IResult> CreateInvite(NewInviteRequest request, TimeProvider time, CancellationToken cancellation)
    {
        if (request.Days is < 1 or > 3650)
        {
            throw new PortalException("An invite works for 1 to 3650 days.");
        }

        Invite invite = await invites.Create(
            null,
            new PortalInviteOptions
            {
                Uses = request.Uses,
                Expires = request.Days is { } days ? time.GetUtcNow().AddDays(days) : null,
                NeedsApproval = request.NeedsApproval,
                AllowsSignUp = true,
            },
            cancellation);
        return Replies.Done("Invite link:", link: invites.Url(invite));
    }

    private async Task<IReadOnlyList<RoleView>> Roles(CancellationToken cancellation)
        => [.. (await roles.List(cancellation)).Select(role => new RoleView { Id = role.Id, Name = role.Name, IsAdmin = role.IsAdmin })];

    private string State(User user)
        => user.IsPending && user.PasswordHash is not null ? "Waiting"
            : user.IsDisabled ? "Disabled"
            : user.IsUnconfirmed ? "Unconfirmed"
            : user.PasswordHash is null ? "Invited"
            : "Active";
}
