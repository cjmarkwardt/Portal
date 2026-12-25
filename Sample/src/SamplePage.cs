namespace Markwardt.Portal.Sample;

/// <summary>
/// Puts text into a page with the portal's header.
/// </summary>
internal static class SamplePage
{
    /// <summary>Builds a page. The body is HTML, so what goes into it has to be encoded.</summary>
    public static IResult Of(HttpContext context, string title, string body)
        => Results.Content(
            $"""
            <!doctype html>
            <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>{HtmlEncoder.Default.Encode(title)}</title></head>
            <body style="margin:0;font:15px/1.5 system-ui,sans-serif">
            {PortalHeader.Render(context)}
            <main style="padding:1rem"><h1>{HtmlEncoder.Default.Encode(title)}</h1>
            {body}
            </main></body></html>
            """,
            "text/html; charset=utf-8");
}
