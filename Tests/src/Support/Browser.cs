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

    /// <summary>Asks the API as the web app does: a change with its header and from its own address.</summary>
    public async Task<(HttpStatusCode Status, string Body)> Call(string url, object? body = null, HttpMethod? method = null)
    {
        method ??= body is null ? HttpMethod.Get : HttpMethod.Post;
        using HttpRequestMessage request = new(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }

        if (method != HttpMethod.Get)
        {
            request.Headers.Add("X-Portal", "1");
            request.Headers.Add("Origin", new Uri(url).GetLeftPart(UriPartial.Authority));
        }

        (HttpStatusCode status, string text, _) = await Send(request);
        return (status, text);
    }

    /// <summary>Reads something from the API, which must answer.</summary>
    public async Task<T> Read<T>(string url)
    {
        (HttpStatusCode status, string body) = await Call(url);
        Assert.True(status == HttpStatusCode.OK, $"{url} was answered {status}: {body}");
        return JsonSerializer.Deserialize<T>(body, JsonSerializerOptions.Web)!;
    }

    /// <summary>Asks for a change; a refusal comes back as an outcome that is an error.</summary>
    public async Task<Reply> Post(string url, object? body = null)
    {
        (HttpStatusCode status, string text) = await Call(url, body ?? new { }, HttpMethod.Post);
        return Outcome(url, status, text);
    }

    /// <summary>Asks for a change, which must be made.</summary>
    public async Task<Reply> Do(string url, object? body = null)
    {
        Reply reply = await Post(url, body);
        Assert.False(reply.IsError && reply.Url is null, $"{url} was refused: {reply.Message}");
        return reply;
    }

    /// <summary>Asks for something to be removed.</summary>
    public async Task<Reply> Delete(string url)
    {
        (HttpStatusCode status, string text) = await Call(url, method: HttpMethod.Delete);
        return Outcome(url, status, text);
    }

    public async Task<(HttpStatusCode Status, string Body, Uri Address)> Send(HttpRequestMessage request)
    {
        using HttpResponseMessage response = await Http.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(), response.RequestMessage!.RequestUri!);
    }

    public void Dispose()
        => Http.Dispose();

    private Reply Outcome(string url, HttpStatusCode status, string body)
    {
        if (status == HttpStatusCode.OK)
        {
            return JsonSerializer.Deserialize<Reply>(body, JsonSerializerOptions.Web)!;
        }

        Assert.True(body.StartsWith('{'), $"{url} was answered {status}: {body}");
        return new Reply { Message = JsonSerializer.Deserialize<Failure>(body, JsonSerializerOptions.Web)!.Error, IsError = true };
    }
}
