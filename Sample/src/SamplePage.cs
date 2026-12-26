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
            <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>{HtmlEncoder.Default.Encode(title)}</title><link rel="stylesheet" href="/sample.css"></head>
            <body>
            {PortalHeader.Render(context)}
            <main><h1>{HtmlEncoder.Default.Encode(title)}</h1>
            {body}
            </main></body></html>
            """,
            "text/html; charset=utf-8");
}
