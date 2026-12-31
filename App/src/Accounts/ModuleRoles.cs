namespace Markwardt.Portal;

/// <summary>
/// The roles of modules.
/// </summary>
internal static class ModuleRoles
{
    extension(PortalManifest manifest)
    {
        /// <summary>
        /// Gets the roles admins can give for a module: those it declares, or, for one that declares none and is not
        /// open, a plain one for using it.
        /// </summary>
        public IReadOnlyList<ManifestRole> OfferedRoles
            => manifest.Roles.Count > 0 || manifest.Open ? manifest.Roles : [new ManifestRole { Id = "access", Name = "Access" }];
    }
}
