namespace Markwardt.Portal.Sdk;

/// <summary>
/// The portal's services, reached over its local socket with the key it gave the app.
/// </summary>
internal sealed class HostedPortal(PortalEnvironment environment, HttpClient http) : IPortal, IPortalUsers, IPortalMail
{
    public IPortalUsers Users => this;

    public IPortalMail Mail => this;

    public string DataFolder => environment.DataFolder;

    public static HttpClient Connect(PortalEnvironment environment)
    {
        UnixDomainSocketEndPoint endpoint = new(environment.ApiSocket!);
        SocketsHttpHandler handler = new()
        {
            ConnectCallback = async (_, cancellation) =>
            {
                Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                try
                {
                    await socket.ConnectAsync(endpoint, cancellation);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        };

        HttpClient client = new(handler) { BaseAddress = new Uri("http://portal/api/") };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", environment.ApiKey);
        return client;
    }

    public async Task<PortalAppDetails> App(CancellationToken cancellation = default)
        => await http.GetFromJsonAsync<PortalAppDetails>("app", PortalProtocol.Json, cancellation) ?? throw new HttpRequestException("The portal sent no app details.");

    public async Task<IReadOnlyList<PortalUser>> List(CancellationToken cancellation = default)
        => await http.GetFromJsonAsync<PortalUser[]>("users", PortalProtocol.Json, cancellation) ?? [];

    public async Task<PortalUser?> Get(string id, CancellationToken cancellation = default)
    {
        using HttpResponseMessage response = await http.GetAsync($"users/{Uri.EscapeDataString(id)}", cancellation);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<PortalUser>(PortalProtocol.Json, cancellation);
    }

    public async Task Send(MailMessage message, CancellationToken cancellation = default)
    {
        using HttpResponseMessage response = await http.PostAsJsonAsync("mail", message, PortalProtocol.Json, cancellation);
        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            throw new ArgumentException(await response.Content.ReadAsStringAsync(cancellation), nameof(message));
        }

        response.EnsureSuccessStatusCode();
    }
}
