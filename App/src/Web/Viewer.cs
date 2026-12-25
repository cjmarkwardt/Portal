namespace Markwardt.Portal;

/// <summary>
/// The signed-in person looking at a page of the portal.
/// </summary>
internal sealed record Viewer(User User, Session Session, Access Access)
{
    /// <summary>Gets the viewer of a request on the portal's host.</summary>
    public static Viewer? Of(HttpContext context)
        => context.Items[typeof(Viewer)] as Viewer;
}
