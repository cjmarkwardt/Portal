namespace Markwardt.Portal.Dev.Tests;

/// <summary>Stands in for Dev where a file is sent to it, whole or in parts.</summary>
internal sealed class PartServer
{
    /// <summary>Makes one that has nothing yet.</summary>
    public PartServer()
    {
        Mock<HttpMessageHandler> handler = new();
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Returns((HttpRequestMessage request, CancellationToken cancellation) => Answer(request, cancellation));
        Handler = handler.Object;
    }

    private readonly MemoryStream held = new();

    /// <summary>Gets what answers an <see cref="HttpClient" />.</summary>
    public HttpMessageHandler Handler { get; }

    /// <summary>Gets or sets which request, counted from one, gets no further than what stands in front.</summary>
    public int FailAt { get; set; }

    /// <summary>Gets or sets at which request what had arrived is lost.</summary>
    public int LoseAt { get; set; }

    /// <summary>Gets or sets whether parts are not known, so that every request is a whole file.</summary>
    public bool IsOld { get; set; }

    /// <summary>Gets or sets what a whole file is answered with.</summary>
    public string Whole { get; set; } = "{}";

    /// <summary>Gets the path and query of every request.</summary>
    public List<string> Requests { get; } = [];

    /// <summary>Gets where each part sent started.</summary>
    public List<long> Offsets { get; } = [];

    /// <summary>Gets the last whole file that arrived.</summary>
    public byte[] Taken { get; private set; } = [];

    private async Task<HttpResponseMessage> Answer(HttpRequestMessage request, CancellationToken cancellation)
    {
        byte[] body = await request.Content!.ReadAsByteArrayAsync(cancellation);
        string url = request.RequestUri!.PathAndQuery;
        Requests.Add(url);
        Dictionary<string, string> query = url[(url.IndexOf('?') + 1)..].Split('&').Select(pair => pair.Split('=')).ToDictionary(pair => pair[0], pair => pair[1]);
        bool isPart = query.TryGetValue("offset", out string? given);
        if (isPart)
        {
            Offsets.Add(long.Parse(given!, CultureInfo.InvariantCulture));
        }

        if (Requests.Count == FailAt)
        {
            return new(HttpStatusCode.BadGateway) { Content = new StringContent("Bad Gateway") };
        }

        if (!isPart || IsOld)
        {
            Taken = body;
            return Json(Whole);
        }

        if (Requests.Count == LoseAt)
        {
            held.SetLength(0);
        }

        if (long.Parse(given!, CultureInfo.InvariantCulture) == held.Length)
        {
            held.Position = held.Length;
            held.Write(body);
            if (held.Length == long.Parse(query["size"], CultureInfo.InvariantCulture))
            {
                Taken = held.ToArray();
                return Json(Whole);
            }
        }

        return Json($$"""{"received":{{held.Length}}}""");
    }

    private HttpResponseMessage Json(string json)
        => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
