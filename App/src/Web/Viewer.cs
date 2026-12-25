namespace Markwardt.Portal;

/// <summary>
/// Who is looking at a page of the portal: a signed-in user with a session, or neither for local administration.
/// </summary>
internal sealed record Viewer(User? User, Session? Session, Access Access)
{
    /// <summary>Gets the viewer of a request to the portal.</summary>
    public static Viewer? Of(HttpContext context)
        => context.Items[typeof(Viewer)] as Viewer;
}
