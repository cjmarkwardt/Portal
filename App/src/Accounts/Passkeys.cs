namespace Markwardt.Portal;

/// <summary>
/// The passkey ceremonies. Passkeys are tied to the portal's domain rather than its subdomain, so that changing the
/// subdomain keeps them; an answer is only taken from the portal's own pages, not from the other hosts of the domain.
/// What a browser was asked is kept here, to be answered once and soon.
/// </summary>
internal interface IPasskeys
{
    /// <summary>Asks a browser to make a passkey for an account.</summary>
    Task<PasskeyChallenge> Register(HttpContext context, User user, string session, CancellationToken cancellation = default);

    /// <summary>Takes the passkey a browser made and saves it under a name.</summary>
    /// <exception cref="PortalException">The answer is not to what this session was just asked.</exception>
    Task Add(HttpContext context, User user, string session, PasskeyAnswer answer, string name, CancellationToken cancellation = default);

    /// <summary>
    /// Asks a browser to use a passkey: to sign in with whichever it has, or, for a signed-in user, to say who they are.
    /// </summary>
    Task<PasskeyChallenge> Challenge(HttpContext context, User? user = null, string? session = null, CancellationToken cancellation = default);

    /// <summary>Checks the answer to a challenge of the same kind and returns whose passkey it was.</summary>
    /// <exception cref="PortalException">It does not prove anything.</exception>
    Task<string> Verify(HttpContext context, PasskeyAnswer answer, string? userId = null, string? session = null, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Passkeys(IUserStore users, IPasskeyStore store, IAppStore apps, TimeProvider time, PortalConfig config) : IPasskeys
{
    private readonly TimeSpan patience = TimeSpan.FromMinutes(5);

    // Anyone can ask to sign in, so what is remembered of that has a bound.
    private readonly int most = 10000;

    private readonly int perUser = 20;

    private readonly ConcurrentDictionary<string, Asked> asked = new();

    private enum Purpose
    {
        Register,
        SignIn,
        Confirm,
    }

    /// <inheritdoc />
    public async Task<PasskeyChallenge> Register(HttpContext context, User user, string session, CancellationToken cancellation = default)
    {
        if ((await store.List(user.Id, cancellation)).Count >= perUser)
        {
            throw new PortalException($"An account has at most {perUser} passkeys. Remove one first.");
        }

        using UserManager<User> manager = Manager();
        PasskeyCreationOptionsResult result = await Handler(manager).MakeCreationOptionsAsync(
            new PasskeyUserEntity { Id = user.Id, Name = user.Email, DisplayName = user.Name.Length > 0 ? user.Name : user.Email },
            context);
        return Keep(Purpose.Register, result.AttestationState, result.CreationOptionsJson, user.Id, session);
    }

    /// <inheritdoc />
    public async Task Add(HttpContext context, User user, string session, PasskeyAnswer answer, string name, CancellationToken cancellation = default)
    {
        string title = PersonName.Of(name);
        Asked request = Take(answer, Purpose.Register, user.Id, session);
        using UserManager<User> manager = Manager();
        PasskeyAttestationResult result;
        try
        {
            result = await Handler(manager).PerformAttestationAsync(new PasskeyAttestationContext { HttpContext = context, CredentialJson = answer.Credential, AttestationState = request.State });
        }
        catch (Exception exception) when (exception is PasskeyException or JsonException or FormatException or InvalidOperationException or ArgumentException)
        {
            throw Refused(exception);
        }

        if (!result.Succeeded || result.UserEntity.Id != user.Id || !result.Passkey.IsUserVerified)
        {
            throw Refused(result.Failure);
        }

        result.Passkey.Name = title.Length > 0 ? title : "Passkey";
        await store.Save(user.Id, result.Passkey, cancellation);
    }

    /// <inheritdoc />
    public async Task<PasskeyChallenge> Challenge(HttpContext context, User? user = null, string? session = null, CancellationToken cancellation = default)
    {
        using UserManager<User> manager = Manager();
        PasskeyRequestOptionsResult result = await Handler(manager).MakeRequestOptionsAsync(user!, context);
        return Keep(user is null ? Purpose.SignIn : Purpose.Confirm, result.AssertionState, result.RequestOptionsJson, user?.Id, session);
    }

    /// <inheritdoc />
    public async Task<string> Verify(HttpContext context, PasskeyAnswer answer, string? userId = null, string? session = null, CancellationToken cancellation = default)
    {
        Asked request = Take(answer, userId is null ? Purpose.SignIn : Purpose.Confirm, userId, session);
        using UserManager<User> manager = Manager();
        PasskeyAssertionResult<User> result;
        try
        {
            result = await Handler(manager).PerformAssertionAsync(new PasskeyAssertionContext { HttpContext = context, CredentialJson = answer.Credential, AssertionState = request.State });
        }
        catch (Exception exception) when (exception is PasskeyException or JsonException or FormatException or InvalidOperationException or ArgumentException)
        {
            throw Refused(exception);
        }

        if (!result.Succeeded || (userId is not null && result.User.Id != userId))
        {
            throw Refused(result.Failure);
        }

        await store.Save(result.User.Id, result.Passkey, cancellation);
        return result.User.Id;
    }

    private PortalException Refused(Exception? cause)
        => new("That passkey was not accepted.", cause ?? new InvalidOperationException("The answer did not check out."));

    private PasskeyChallenge Keep(Purpose purpose, string? state, string options, string? userId, string? session)
    {
        DateTimeOffset now = time.GetUtcNow();
        foreach ((string key, Asked old) in asked)
        {
            if (old.Expires <= now)
            {
                asked.TryRemove(key, out _);
            }
        }

        while (asked.Count >= most)
        {
            asked.TryRemove(asked.MinBy(pair => pair.Value.Expires).Key, out _);
        }

        string id = Secrets.New();
        asked[id] = new Asked(purpose, state ?? string.Empty, userId, session, now + patience);
        return new PasskeyChallenge { State = id, Options = options };
    }

    private Asked Take(PasskeyAnswer answer, Purpose purpose, string? userId, string? session)
        => asked.TryRemove(answer.State, out Asked? found)
            && found.Expires > time.GetUtcNow() && found.Purpose == purpose && found.UserId == userId && found.Session == session
            ? found
            : throw new PortalException("That took too long. Try again.");

    private UserManager<User> Manager()
        => new(
            new PasskeyUserStore(users, store),
            Options.Create(new IdentityOptions()),
            new PasswordHasher<User>(),
            [],
            [],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            null!,
            NullLogger<UserManager<User>>.Instance);

    private PasskeyHandler<User> Handler(UserManager<User> manager)
        => new(manager, Options.Create(new IdentityPasskeyOptions
        {
            ServerDomain = config.Domain,
            AuthenticatorTimeout = patience,
            UserVerificationRequirement = "required",
            ResidentKeyRequirement = "required",
            ValidateOrigin = async origin => !origin.CrossOrigin && await IsPortal(origin.Origin),
        }));

    // The portal's own address and each module's, and no other subdomain, which may be served by another program.
    private async ValueTask<bool> IsPortal(string origin)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out Uri? from))
        {
            return false;
        }

        string host = from.Host.ToLowerInvariant();
        string suffix = $".{config.Domain.ToLowerInvariant()}";
        string? subdomain = host.EndsWith(suffix, StringComparison.Ordinal) ? host[..^suffix.Length] : null;
        string? expected = host == config.PortalHost.ToLowerInvariant() ? config.PortalUrl
            : subdomain is not null && await apps.FindBySubdomain(subdomain) is not null ? config.Url(subdomain)
            : null;
        return expected is not null && Uri.Compare(from, new Uri(expected), UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
    }

    private sealed record Asked(Purpose Purpose, string State, string? UserId, string? Session, DateTimeOffset Expires);
}
