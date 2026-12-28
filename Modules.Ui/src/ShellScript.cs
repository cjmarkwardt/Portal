namespace Markwardt.Portal.Modules.Ui;

/// <summary>
/// The script of the shared components.
/// </summary>
internal static class ShellScript
{
    /// <summary>Gets where it is. The file keeps its name from version to version, so a copy a browser still holds would miss what is new in it.</summary>
    public static string Address { get; } = $"./_content/Markwardt.Portal.Modules.Ui/shell.js?v={typeof(ShellScript).Assembly.ManifestModule.ModuleVersionId:N}";
}
