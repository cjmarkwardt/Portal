namespace Markwardt.Portal;

/// <summary>
/// The pages the server itself writes, which only say something: what the gateway and the portal answer before
/// the web app is involved.
/// </summary>
internal static class Page
{
    private static readonly string style = """
        :root{color-scheme:light dark;--bg:#f6f7f9;--card:#fff;--text:#1a1d21;--line:#d9dde3;--accent:#2563eb}
        @media (prefers-color-scheme:dark){:root{--bg:#111316;--card:#1a1d22;--text:#e8eaed;--line:#31363e;--accent:#60a5fa}}
        *{box-sizing:border-box}body{margin:0;font:15px/1.5 system-ui,sans-serif;background:var(--bg);color:var(--text)}
        a{color:var(--accent)}main{max-width:26rem;margin:8vh auto 0;padding:1rem;overflow-wrap:break-word}h1{font-size:1.5rem;margin:.5rem 0 1rem}
        div{background:var(--card);border:1px solid var(--line);border-radius:.6rem;padding:0 1rem}
        """;

    /// <summary>Writes a page that says something.</summary>
    public static Task Message(HttpContext context, int status, string title, string text, (string Url, string Text)? link = null, int? refresh = null)
    {
        Html anchor = link is { } target ? Html.Of($"""<p><a href="{target.Url}">{target.Text}</a></p>""") : Html.Empty;
        Html reload = refresh is { } seconds ? Html.Of($"""<meta http-equiv="refresh" content="{seconds}">""") : Html.Empty;
        Html page = Html.Of($"""
            <!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">{reload}<title>{title} - Portal</title><style>{Html.Trusted(style)}</style></head>
            <body><main><h1>{title}</h1><div><p>{text}</p>{anchor}</div></main></body></html>
            """);
        context.Response.StatusCode = status;
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; frame-ancestors 'none'";
        return context.Response.WriteAsync(page.Value);
    }
}
