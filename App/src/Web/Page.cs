namespace Markwardt.Portal;

/// <summary>
/// The layout and the building blocks of the portal's pages.
/// </summary>
internal static class Page
{
    private static readonly string style = """
        :root{color-scheme:light dark;--bg:#f6f7f9;--card:#fff;--text:#1a1d21;--muted:#666d76;--line:#d9dde3;--accent:#2563eb;--bad:#b91c1c;--good:#15803d;--warn:#a16207}
        @media (prefers-color-scheme:dark){:root{--bg:#111316;--card:#1a1d22;--text:#e8eaed;--muted:#9aa1ab;--line:#31363e;--accent:#60a5fa;--bad:#f87171;--good:#4ade80;--warn:#facc15}}
        *{box-sizing:border-box}body{margin:0;font:15px/1.5 system-ui,sans-serif;background:var(--bg);color:var(--text)}
        a{color:var(--accent)}main{max-width:66rem;margin:0 auto;padding:1rem;overflow-wrap:break-word}main.narrow{max-width:26rem;margin-top:8vh}
        h1{font-size:1.5rem;margin:.5rem 0 1rem}h2{font-size:1.1rem;margin:0 0 .75rem}
        .card{background:var(--card);border:1px solid var(--line);border-radius:.6rem;padding:1rem;margin-bottom:1rem;overflow-x:auto}
        .columns{columns:24rem 2;column-gap:1rem}.columns>.card{break-inside:avoid}
        label{display:block;margin:.5rem 0 .2rem;font-weight:600}label.check{display:flex;gap:.5rem;align-items:center;font-weight:400;margin:.25rem 0}
        input[type=text],input[type=email],input[type=password],input[type=number],select{width:100%;max-width:28rem;padding:.5rem;border:1px solid var(--line);border-radius:.4rem;background:var(--bg);color:var(--text);font:inherit}
        button{margin-top:.75rem;padding:.45rem .9rem;border:0;border-radius:.4rem;background:var(--accent);color:#fff;font:inherit;cursor:pointer}
        @media (prefers-color-scheme:dark){button{color:#0b0d10}}
        button.quiet{background:transparent;color:var(--accent);border:1px solid var(--line)}button.danger{background:var(--bad)}
        form:not(.inline) button{display:block}form.inline{display:inline-block;margin:.25rem .5rem .25rem 0}form.inline button{margin-top:0}
        table{width:100%;border-collapse:collapse}th,td{text-align:left;padding:.45rem .5rem;border-bottom:1px solid var(--line);vertical-align:top}
        .muted{color:var(--muted)}.bad{color:var(--bad)}.good{color:var(--good)}.warn{color:var(--warn)}
        .flash{border-left:4px solid var(--good)}.flash.bad{border-left-color:var(--bad);color:var(--text)}
        .install{display:flex;flex-wrap:wrap;gap:.5rem;align-items:center;margin:.5rem 0}.install span{width:16rem}.card .install input[type=text]{flex:1;min-width:8rem;max-width:16rem}.card .install button{display:block;width:auto;margin:0}
        .waiting{border-left:4px solid var(--warn)}.waiting table{max-width:32rem}.waiting td{vertical-align:middle}td.end{text-align:right;width:1%}td.end form{margin:0}
        .tiles{display:grid;grid-template-columns:repeat(auto-fill,minmax(14rem,1fr));gap:1rem}.tiles a{display:block;text-decoration:none;color:inherit;margin:0}
        .tiles a:hover{border-color:var(--accent)}pre{overflow:auto;max-height:28rem;background:var(--bg);padding:.75rem;border-radius:.4rem;font-size:12px}
        code.link{display:block;overflow-wrap:anywhere;background:var(--bg);padding:.6rem;border-radius:.4rem;user-select:all}
        header{display:flex;gap:1rem;align-items:center;padding:0 1rem;background:var(--card);border-bottom:1px solid var(--line)}
        header a{text-decoration:none}header .brand{font-weight:700;font-size:1.1rem}
        .account{display:flex;gap:1rem;align-items:center;margin-left:auto;min-width:0}.account>*{white-space:nowrap}.account .who{overflow:hidden;text-overflow:ellipsis}
        @media (max-width:47.99rem){
        .install span{width:100%}
        header a,header .account>*{line-height:3rem}
        nav{position:fixed;left:0;right:0;bottom:0;z-index:1;display:flex;background:var(--card);border-top:1px solid var(--line);padding-bottom:env(safe-area-inset-bottom)}
        nav a{flex:auto;text-align:center;color:var(--muted);border-top:2px solid transparent}nav a[aria-current]{color:var(--accent);border-top-color:var(--accent);font-weight:600}
        body.tabs{padding-bottom:calc(3.5rem + env(safe-area-inset-bottom))}
        main{padding:.75rem}main.narrow{margin-top:1rem}.card{padding:.875rem}
        input[type=text],input[type=email],input[type=password],input[type=number],select{max-width:none;min-height:2.75rem;font-size:16px}
        button{min-height:2.75rem}form:not(.inline) button{width:100%}label.check{min-height:2.5rem}label.check input{width:1.2rem;height:1.2rem}
        table.stack,.stack tbody,.stack tr,.stack td{display:block}.stack tr:first-child{display:none}
        .stack tr{padding:.6rem 0;border-bottom:1px solid var(--line)}.stack tr:last-child{border-bottom:0}
        .stack td{position:relative;min-height:calc(1.5em + .3rem);padding:.15rem 0 .15rem 6rem;border:0;overflow-wrap:anywhere}
        .stack td::before{content:attr(data-label);position:absolute;left:0;color:var(--muted)}
        .stack td:not([data-label]){padding-left:0;font-weight:600}.stack td:not([data-label]) div{font-weight:400}
        }
        @media (min-width:48rem){
        body.shell{padding-left:13rem}
        header{position:fixed;top:0;bottom:0;left:0;width:13rem;flex-direction:column;align-items:stretch;gap:.5rem;padding:1rem .75rem;overflow-y:auto;border-bottom:0;border-right:1px solid var(--line)}
        header .brand{padding:0 .75rem .5rem}
        nav{display:flex;flex-direction:column;gap:.15rem}nav a{padding:.45rem .75rem;border-radius:.4rem;color:var(--text)}
        nav a:hover,nav a[aria-current]{background:var(--bg)}nav a[aria-current]{color:var(--accent);font-weight:600}
        .account{flex-direction:column;align-items:stretch;gap:.35rem;margin:auto 0 0;padding:0 .75rem}
        .account>*{white-space:normal;overflow-wrap:anywhere}
        }
        """;

    /// <summary>Writes a whole page.</summary>
    public static Task Write(HttpContext context, string title, Html body, int status = StatusCodes.Status200OK, bool narrow = false, int? refresh = null)
    {
        Viewer? viewer = Viewer.Of(context);
        Html reload = refresh is { } seconds ? Html.Of($"""<meta http-equiv="refresh" content="{seconds}">""") : Html.Empty;
        Html header = viewer is null ? Html.Empty : Header(context, viewer);
        // A signed-in page has a sidebar on a desktop and, for an administrator, a tab bar on a phone.
        string layout = viewer is null ? string.Empty : viewer.Access.IsAdmin ? "shell tabs" : "shell";
        (string Text, bool IsError)? message = viewer is null ? null : context.RequestServices.GetRequiredService<IFlash>().Take(context);
        Html flash = message is { } shown ? Html.Of($"""<div class="card flash {(shown.IsError ? "bad" : string.Empty)}" role="status">{shown.Text}</div>""") : Html.Empty;
        Html page = Html.Of($"""
            <!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover">{reload}<title>{title} - Portal</title><style>{Html.Trusted(style)}</style></head>
            <body class="{layout}">{header}<main class="{(narrow ? "narrow" : string.Empty)}">{flash}<h1>{title}</h1>{body}</main></body></html>
            """);
        context.Response.StatusCode = status;
        context.Response.ContentType = "text/html; charset=utf-8";
        return context.Response.WriteAsync(page.Value);
    }

    /// <summary>Writes a page that only says something.</summary>
    public static Task Message(HttpContext context, int status, string title, string text, (string Url, string Text)? link = null, int? refresh = null)
    {
        Html anchor = link is { } target ? Html.Of($"""<p><a href="{target.Url}">{target.Text}</a></p>""") : Html.Empty;
        return Write(context, title, Html.Of($"""<div class="card"><p>{text}</p>{anchor}</div>"""), status, narrow: true, refresh);
    }

    /// <summary>Makes a form that posts to the portal, with a forgery token unless it is local administration.</summary>
    public static Html Form(HttpContext context, string action, Html content, bool inline = false)
    {
        Html token = Html.Empty;
        if (Viewer.Of(context) is not { User: null })
        {
            AntiforgeryTokenSet tokens = context.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(context);
            token = Html.Of($"""<input type="hidden" name="{tokens.FormFieldName}" value="{tokens.RequestToken}">""");
        }

        return Html.Of($"""<form method="post" action="{action}" class="{(inline ? "inline" : string.Empty)}">{token}{content}</form>""");
    }

    /// <summary>Makes a form that is just one button.</summary>
    public static Html Button(HttpContext context, string action, string text, string style = "quiet")
        => Form(context, action, Html.Of($"""<button class="{style}">{text}</button>"""), inline: true);

    /// <summary>Makes a labelled field.</summary>
    public static Html Field(string label, string name, string type = "text", string value = "", bool required = true, string autocomplete = "off", string placeholder = "")
    {
        Html needed = required ? Html.Of($"required") : Html.Empty;
        return Html.Of($"""<label for="{name}">{label}</label><input type="{type}" id="{name}" name="{name}" value="{value}" autocomplete="{autocomplete}" placeholder="{placeholder}" {needed}>""");
    }

    /// <summary>Makes a checkbox with its label.</summary>
    public static Html Check(string label, string name, string value = "on", bool ticked = false)
        => Html.Of($"""<label class="check"><input type="checkbox" name="{name}" value="{value}" {(ticked ? Html.Of($"checked") : Html.Empty)}> {label}</label>""");

    private static Html Header(HttpContext context, Viewer viewer)
    {
        (string Path, string Text)[] sections = [("/admin/modules", "Modules"), ("/admin/users", "Users"), ("/admin/roles", "Roles"), ("/admin/mail", "Mail"), ("/admin/system", "System")];
        Html menu = viewer.Access.IsAdmin
            ? Html.Of($"""<nav>{sections.Select(section => Html.Of($"""<a href="{section.Path}" {(context.Request.Path.StartsWithSegments(section.Path) ? Html.Of($"""aria-current="page" """) : Html.Empty)}>{section.Text}</a>"""))}</nav>""")
            : Html.Empty;
        Html account = viewer.User is { } user
            ? Html.Of($"""<a class="who" href="/account">{user.Email}</a><a href="/logout">Sign out</a>""")
            : Html.Of($"""<span class="muted">Local admin</span>""");
        return Html.Of($"""<header><a class="brand" href="/">Portal</a>{menu}<div class="account">{account}</div></header>""");
    }
}
