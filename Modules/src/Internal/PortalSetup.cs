namespace Markwardt.Portal.Modules;

/// <summary>
/// Puts a module's web app together, the same way inside the portal and outside it.
/// </summary>
internal static class PortalSetup
{
    /// <summary>Builds the app of a module, which the caller then starts.</summary>
    /// <param name="module">The module.</param>
    /// <param name="builder">The builder, already configured with the module's settings.</param>
    /// <param name="environment">Where the module runs.</param>
    /// <param name="portal">The portal's services for this module.</param>
    /// <param name="replace">Replaces services after the module has added its own, so that the module cannot take them back.</param>
    public static WebApplication Build(
        IPortalModule module,
        WebApplicationBuilder builder,
        PortalEnvironment environment,
        Func<IServiceProvider, IPortal> portal,
        Action<IServiceCollection>? replace = null)
    {
        Directory.CreateDirectory(environment.DataFolder);
        builder.Services.AddSingleton(environment);
        builder.Services.AddSingleton(portal);
        builder.Services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(environment.DataFolder, ".keys")))
            .SetApplicationName(environment.AppId);
        // Linux has nothing to lock the keys to the account with. Saying they are stored plain on purpose stops the warning about it.
        builder.Services.Configure<KeyManagementOptions>(options => options.XmlEncryptor = new NullXmlEncryptor());
        builder.Services.AddAuthentication(PortalAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, PortalAuthenticationHandler>(PortalAuthenticationHandler.SchemeName, null);
        builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        builder.Services.AddSingleton<IAuthorizationHandler, PermissionHandler>();
        builder.Services.AddAuthorization();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.MimeTypes = [.. ResponseCompressionDefaults.MimeTypes, "application/wasm", "application/octet-stream"];
        });
        builder.Services.AddCascadingAuthenticationState();
        module.Add(builder);
        replace?.Invoke(builder.Services);

        WebApplication app = builder.Build();
        app.UseMiddleware<PortalMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        module.Use(app);
        return app;
    }
}
