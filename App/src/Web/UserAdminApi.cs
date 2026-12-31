namespace Markwardt.Portal;

/// <summary>
/// What an administrator does with users and signing up.
/// </summary>
internal sealed class UserAdminApi(
    IAccountService accounts,
    ISignUpPolicy signUp,
    IUserStore users,
    IRoleStore roles,
    IAvatarStore avatars,
    IModuleCatalog catalog,
    IAccountDeletion deletion) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/_portal/admin/users", List);
        endpoints.MapGet("/_portal/admin/signup", ShowSignUp);
        endpoints.MapPost("/_portal/admin/signup", Configure);
        endpoints.MapGet("/_portal/admin/users/{id}", Show);
        endpoints.MapPost("/_portal/admin/users/{id}/email", (string id, EmailRequest request, CancellationToken cancellation) => Change(accounts.SetEmail(id, request.Email, cancellation), "Email saved."));
        endpoints.MapPost("/_portal/admin/users/{id}/name", (string id, NameRequest request, CancellationToken cancellation) => Change(accounts.SetName(id, request.Name, cancellation), "Name saved."));
        endpoints.MapPost("/_portal/admin/users/{id}/roles", SetRoles);
        endpoints.MapPost("/_portal/admin/users/{id}/disable", (string id, CancellationToken cancellation) => Change(accounts.SetDisabled(id, true, cancellation), "Disabled."));
        endpoints.MapPost("/_portal/admin/users/{id}/enable", (string id, CancellationToken cancellation) => Change(accounts.SetDisabled(id, false, cancellation), "Enabled."));
        endpoints.MapPost("/_portal/admin/users/{id}/confirm", (string id, CancellationToken cancellation) => Change(accounts.Confirm(id, cancellation), "Confirmed."));
        endpoints.MapPost("/_portal/admin/users/{id}/verify", (string id, VerifyRequest request, CancellationToken cancellation) => Change(accounts.SetVerified(id, request.Verified, request.Name, cancellation), request.Verified ? "Verified." : "Verification removed."));
        endpoints.MapPost("/_portal/admin/users/{id}/avatar/remove", (string id, CancellationToken cancellation) => Change(avatars.Remove(id, cancellation), "Avatar removed."));
        endpoints.MapPost("/_portal/admin/users/{id}/link", MakeLink);
        endpoints.MapPost("/_portal/admin/users/{id}/delete", Delete);
        endpoints.MapGet("/_portal/admin/users/{id}/deletion", Warnings);
    }

    private async Task<UsersView> List(CancellationToken cancellation)
    {
        ILookup<string, HeldRole> held = await roles.All(cancellation);
        return new UsersView
        {
            Users =
            [
                .. (await users.List(cancellation)).Select(user => new UserRow
                {
                    Id = user.Id,
                    Email = user.Email,
                    Name = user.Name,
                    Avatar = user.AvatarVersion,
                    Roles = string.Join(", ", Offered().SelectMany(group => group.Roles.Where(role => held[user.Id].Contains(new HeldRole(group.Module, role.Id))).Select(role => role.Name))),
                    State = State(user),
                    IsVerified = user.IsVerified,
                }),
            ],
        };
    }

    private async Task<SignUpView> ShowSignUp(CancellationToken cancellation)
    {
        SignUpSettings current = await signUp.Settings(cancellation);
        return new SignUpView { ConfirmsEmail = current.ConfirmsEmail, MailLimit = current.MailLimit, AddressLimit = current.AddressLimit };
    }

    private async Task<IResult> Configure(SignUpView request, CancellationToken cancellation)
    {
        await signUp.Configure(new SignUpSettings { ConfirmsEmail = request.ConfirmsEmail, MailLimit = request.MailLimit, AddressLimit = request.AddressLimit }, cancellation);
        return Replies.Done("Saved.");
    }

    private async Task<IResult> Show(string id, CancellationToken cancellation)
        => await users.Find(id, cancellation) is { } user
            ? Results.Json(new UserView
            {
                Id = user.Id,
                Email = user.Email,
                Name = user.Name,
                Avatar = user.AvatarVersion,
                State = State(user),
                IsVerified = user.IsVerified,
                IsDisabled = user.IsDisabled,
                IsConfirmed = user.IsConfirmed,
                Held = [.. (await roles.Held(user.Id, cancellation)).Select(role => new HeldRoleView { Module = role.Module, Id = role.Id })],
                Offered = Offered(),
            })
            : Replies.Refused("That account does not exist.", StatusCodes.Status404NotFound);

    private async Task<IResult> SetRoles(string id, RolesRequest request, CancellationToken cancellation)
    {
        await accounts.SetRoles(id, [.. request.Roles.Select(role => new HeldRole(role.Module, role.Id))], cancellation);
        return Replies.Done("Roles saved.");
    }

    private async Task<IResult> Change(Task change, string done)
    {
        await change;
        return Replies.Done(done);
    }

    // The link is shown, for passing on by hand, such as where mail is not set up.
    private async Task<IResult> MakeLink(string id, CancellationToken cancellation)
    {
        string link = await accounts.MakeLink(id, cancellation);
        return Replies.Done("Password link, good for one day:", link: link);
    }

    private async Task<DeletionView> Warnings(string id, CancellationToken cancellation)
        => new() { Warnings = await deletion.Warnings(id, cancellation) };

    private async Task<IResult> Delete(string id, DeleteAccountRequest request, CancellationToken cancellation)
    {
        await accounts.Delete(id, request.WithContent, cancellation);
        return Replies.Done("Deleted.");
    }

    private IReadOnlyList<RoleGroupView> Offered()
        =>
        [
            new RoleGroupView
            {
                Module = string.Empty,
                Name = "Portal",
                Roles =
                [
                    new RoleOptionView { Id = HeldRole.Admin.Id, Name = "Admin", Description = "Can do anything." },
                    new RoleOptionView { Id = HeldRole.Verifier.Id, Name = "Verifier", Description = "Gives and removes checkmarks." },
                ],
            },
            .. catalog.Modules.Where(module => module.Manifest.OfferedRoles.Count > 0).Select(module => new RoleGroupView
            {
                Module = module.Id,
                Name = module.Manifest.Name,
                Roles = [.. module.Manifest.OfferedRoles.Select(role => new RoleOptionView { Id = role.Id, Name = role.Name, Description = role.Description })],
            }),
        ];

    private string State(User user)
        => user.IsDisabled ? "Disabled"
            : user.IsUnconfirmed ? "Unconfirmed"
            : user.PasswordHash is null ? "No Password"
            : "Active";
}
