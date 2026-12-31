namespace Markwardt.Portal;

/// <summary>
/// The services accounts are handled with, which the server and the command on the machine both use.
/// </summary>
internal static class AccountServices
{
    extension(IServiceCollection services)
    {
        /// <summary>Adds them. The database, settings, mail, time, config, modules and hooks come from the caller.</summary>
        public IServiceCollection AddAccounts()
            => services
                .AddSingleton<IUserStore, UserStore>()
                .AddSingleton<IRoleStore, RoleStore>()
                .AddSingleton<ISessionStore, SessionStore>()
                .AddSingleton<ITokenStore, TokenStore>()
                .AddSingleton<ICodeLimits, CodeLimits>()
                .AddSingleton<ICodes, Codes>()
                .AddSingleton<IInviteStore, InviteStore>()
                .AddSingleton<IAvatarStore, AvatarStore>()
                .AddSingleton<IPasskeyStore, PasskeyStore>()
                .AddSingleton<IPasskeys, Passkeys>()
                .AddSingleton<IPasswords, Passwords>()
                .AddSingleton<ILoginThrottle, LoginThrottle>()
                .AddSingleton<IAddressHasher, AddressHasher>()
                .AddSingleton<IPortalAddresses>(provider => provider.GetRequiredService<IAddressHasher>())
                .AddSingleton<INameRegistry, NameRegistry>()
                .AddSingleton<ISignUpPolicy, SignUpPolicy>()
                .AddSingleton<IAccountGate, AccountGate>()
                .AddSingleton<IAccessService, AccessService>()
                .AddSingleton<IAccountService, AccountService>()
                .AddSingleton<IInviteService, InviteService>()
                .AddSingleton<IJoinService, JoinService>()
                .AddSingleton<IAccountUpgrade, AccountUpgrade>()
                .AddSingleton<INoticeStore, NoticeStore>()
                .AddSingleton<INoticeKinds, NoticeKinds>()
                .AddSingleton<IMessageFiles, MessageFiles>()
                .AddSingleton<IReportService, ReportService>()
                .AddSingleton<IMessageCleanup, MessageCleanup>()
                .AddSingleton<IDeletionList, DeletionList>()
                .AddSingleton<IAccountDeletion, AccountDeletion>();
    }
}
