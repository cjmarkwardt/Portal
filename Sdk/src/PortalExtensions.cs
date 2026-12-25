namespace Markwardt.Portal.Sdk;

/// <summary>
/// Makes an ASP.NET Core app one the portal can host.
/// </summary>
public static class PortalExtensions
{
    extension(WebApplicationBuilder builder)
    {
        /// <summary>
        /// Connects the app to the portal: where it listens, who is signed in, its settings and data folder, and the portal's services. Run outside the portal in the Development environment, a stand-in user is signed in and mail is only logged.
        /// </summary>
        /// <returns>The builder.</returns>
        public WebApplicationBuilder AddPortal()
        {
            PortalEnvironment environment = PortalEnvironment.Read(builder.Configuration, builder.Environment);
            Directory.CreateDirectory(environment.DataFolder);

            if (environment.SettingsFile is { } settings)
            {
                builder.Configuration.AddJsonFile(settings, optional: true, reloadOnChange: false);
            }
            else
            {
                builder.Configuration.AddInMemoryCollection(environment.DefaultSettings(builder.Configuration));
            }

            if (environment.ListenSocket is { } socket)
            {
                File.Delete(socket);
                builder.WebHost.ConfigureKestrel(options => options.ListenUnixSocket(socket));
            }

            builder.Services.AddSingleton(environment);
            builder.Services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(environment.DataFolder, ".keys")))
                .SetApplicationName(environment.AppId);
            // Linux has nothing to lock the keys to the account with. Saying they are stored plain on purpose stops the warning about it.
            builder.Services.Configure<KeyManagementOptions>(options => options.XmlEncryptor = new NullXmlEncryptor());

            if (environment.IsHosted)
            {
                builder.Services.AddSingleton<IPortal>(services => new HostedPortal(environment, HostedPortal.Connect(environment)));
            }
            else
            {
                builder.Services.AddSingleton<IPortal>(services => new StandalonePortal(environment, services.GetRequiredService<ILogger<StandalonePortal>>()));
            }

            builder.Services.AddAuthentication(PortalAuthenticationHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, PortalAuthenticationHandler>(PortalAuthenticationHandler.SchemeName, null);
            builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
            builder.Services.AddSingleton<IAuthorizationHandler, PermissionHandler>();
            builder.Services.AddAuthorization();
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddCascadingAuthenticationState();
            return builder;
        }
    }

    extension(WebApplication app)
    {
        /// <summary>
        /// Applies what the portal says about each request and answers its health check. Call it before the app's own middleware and endpoints.
        /// </summary>
        /// <returns>The app.</returns>
        public WebApplication UsePortal()
        {
            PortalEnvironment environment = app.Services.GetRequiredService<PortalEnvironment>();
            app.UseMiddleware<PortalMiddleware>();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapGet(PortalProtocol.HealthPath, () => Results.Json(new HealthReport { Sdk = environment.SdkVersion, Protocol = PortalProtocol.Version }, PortalProtocol.Json))
                .AllowAnonymous();
            return app;
        }
    }

    extension(HttpContext context)
    {
        /// <summary>Gets what the portal says about the request, or <see langword="null" /> when it did not come through the portal.</summary>
        public PortalIdentity? PortalIdentity => context.Items[typeof(PortalIdentity)] as PortalIdentity;

        /// <summary>Gets the signed-in user, or <see langword="null" /> for a visitor.</summary>
        public PortalUser? PortalUser => context.PortalIdentity?.User;
    }

    extension<TBuilder>(TBuilder endpoint)
        where TBuilder : IEndpointConventionBuilder
    {
        /// <summary>
        /// Lets only users with a permission reach the endpoint.
        /// </summary>
        /// <param name="permission">The identifier of the permission in the manifest.</param>
        /// <returns>The endpoint.</returns>
        public TBuilder RequirePermission(string permission)
            => endpoint.RequireAuthorization(new PermissionAttribute(permission));
    }
}
