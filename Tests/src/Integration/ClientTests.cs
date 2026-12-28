namespace Markwardt.Portal.Tests.Integration;

public sealed class ClientTests
{
    [Fact]
    public async Task TheWebAppIsServedFromThePortalAndItsModules()
    {
        await using TestPortal portal = await TestPortal.Start();
        await portal.Release("v1.0.0");
        using Browser admin = await portal.Admin();
        await portal.Services.GetRequiredService<IAppManager>().Add("owner/sample", "sample");
        using Browser visitor = portal.Browser();

        using HttpResponseMessage page = await visitor.Http.GetAsync($"{portal.Url}/login");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        string policy = Assert.Single(page.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("script-src 'self' 'wasm-unsafe-eval'", policy);
        Assert.DoesNotContain("'unsafe-inline' 'self'", policy);
        string html = await page.Content.ReadAsStringAsync();
        Assert.Contains("_framework/blazor.webassembly.js", html);
        Assert.DoesNotContain("importmap", html);

        foreach (string origin in (string[])[portal.Url, portal.AppUrl("sample")])
        {
            Browser browser = origin == portal.Url ? visitor : admin;
            await browser.Get($"{origin}/");
            foreach ((string path, string type) in new (string, string)[] { ("_framework/blazor.webassembly.js", "text/javascript"), ("_framework/dotnet.js", "text/javascript"), ("_content/Markwardt.Portal.Modules.Ui/portal.css", "text/css"), ("_content/Markwardt.Portal.Modules.Ui/shell.js", "text/javascript") })
            {
                using HttpResponseMessage file = await browser.Http.GetAsync($"{origin}/{path}");
                Assert.True(file.StatusCode == HttpStatusCode.OK, $"{origin}/{path}: {file.StatusCode}");
                Assert.Equal(type, file.Content.Headers.ContentType?.MediaType);

                // Kept by the browser only, and asked about each time, so that an update shows on the next load.
                Assert.True(file.Headers.CacheControl is { Private: true, NoCache: true }, $"{origin}/{path}: {file.Headers.CacheControl}");

                // Asked again with what it was given, it says nothing changed, without failing.
                using HttpRequestMessage again = new(HttpMethod.Get, $"{origin}/{path}");
                again.Headers.IfModifiedSince = file.Content.Headers.LastModified;
                if (file.Headers.ETag is { } tag)
                {
                    again.Headers.IfNoneMatch.Add(tag);
                }

                Assert.Equal(HttpStatusCode.NotModified, (await browser.Send(again)).Status);
            }
        }

        using HttpRequestMessage packed = new(HttpMethod.Get, $"{portal.Url}/_framework/blazor.webassembly.js");
        packed.Headers.AcceptEncoding.ParseAdd("br");
        using HttpResponseMessage compressed = await visitor.Http.SendAsync(packed);
        Assert.Equal("br", Assert.Single(compressed.Content.Headers.ContentEncoding));

        // Whatever does not exist is not the web app's page.
        using HttpResponseMessage missing = await admin.Http.GetAsync($"{portal.Url}/_framework/nothing.js");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }
}
