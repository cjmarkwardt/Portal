namespace Markwardt.Portal.Tests;

/// <summary>
/// A browser that finds every host name on this machine and keeps cookies.
/// </summary>
internal sealed class Browser : IDisposable
{
    public Browser(int port)
    {
        Handler = new SocketsHttpHandler
        {
            CookieContainer = new CookieContainer(),
            UseProxy = false,
            ConnectCallback = async (_, cancellation) =>
            {
                Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                await socket.ConnectAsync(IPAddress.Loopback, port, cancellation);
                return new NetworkStream(socket, ownsSocket: true);
            },
        };
        Http = new HttpClient(Handler) { Timeout = TimeSpan.FromSeconds(60) };
    }

    public SocketsHttpHandler Handler { get; }

    public HttpClient Http { get; }

    /// <summary>Opens a page as a browser would.</summary>
    public async Task<(HttpStatusCode Status, string Body, Uri Address)> Get(string url)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("text/html");
        return await Send(request);
    }

    /// <summary>Submits the form of a page that posts to an action, with its hidden fields.</summary>
    public async Task<(HttpStatusCode Status, string Body, Uri Address)> Submit(string page, string action, params (string Name, string Value)[] fields)
    {
        (HttpStatusCode status, string body, Uri address) = await Get(page);
        Match form = Regex.Match(body, $"<form method=\"post\" action=\"{Regex.Escape(action)}\"[^>]*>(.*?)</form>", RegexOptions.Singleline);
        Assert.True(form.Success, $"There is no form for {action} on {page} ({status}):\n{body}");
        List<KeyValuePair<string, string>> values = [.. Regex.Matches(form.Groups[1].Value, "<input type=\"hidden\" name=\"([^\"]+)\"[^>]*value=\"([^\"]*)\"")
            .Select(match => KeyValuePair.Create(match.Groups[1].Value, WebUtility.HtmlDecode(match.Groups[2].Value)))
            .Where(pair => !fields.Any(field => field.Name == pair.Key))];
        values.AddRange(fields.Select(field => KeyValuePair.Create(field.Name, field.Value)));
        using HttpRequestMessage request = new(HttpMethod.Post, new Uri(address, action)) { Content = new FormUrlEncodedContent(values) };
        request.Headers.Accept.ParseAdd("text/html");
        request.Headers.Referrer = address;
        request.Headers.Add("Origin", address.GetLeftPart(UriPartial.Authority));
        return await Send(request);
    }

    public async Task<(HttpStatusCode Status, string Body, Uri Address)> Send(HttpRequestMessage request)
    {
        using HttpResponseMessage response = await Http.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(), response.RequestMessage!.RequestUri!);
    }

    public void Dispose()
        => Http.Dispose();
}
