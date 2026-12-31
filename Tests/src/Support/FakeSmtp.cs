namespace Markwardt.Portal.Tests;

/// <summary>
/// A mail server that keeps what it is given.
/// </summary>
internal sealed class FakeSmtp : IDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stopping = new();
    private readonly List<string> messages = [];

    public FakeSmtp()
    {
        listener.Start();
        _ = Accept();
    }

    /// <summary>Gets the port listened on.</summary>
    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <summary>Gets the messages received, as sent over the wire.</summary>
    public IReadOnlyList<string> Messages
    {
        get
        {
            lock (messages)
            {
                return [.. messages];
            }
        }
    }

    /// <summary>Waits for the message to an address that says something, and returns it readable.</summary>
    public async Task<string> Receive(string to, string containing)
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(30))
        {
            if (Messages.Select(Readable).FirstOrDefault(message => message.Contains($"To: {to}", StringComparison.Ordinal) && message.Contains(containing, StringComparison.Ordinal)) is { } found)
            {
                return found;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"No mail to {to} with '{containing}' arrived among:\n{string.Join('\n', Messages.Select(Readable))}");
    }

    /// <summary>Waits for the code mail of an address that is the given one in order, and returns its code.</summary>
    public async Task<string> Code(string to, int nth = 1)
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(30))
        {
            string[] codes = [.. Messages.Select(Readable)
                .Where(message => message.Contains($"To: {to}", StringComparison.Ordinal))
                .Select(message => Regex.Match(message, "Your code is ([0-9]{6})"))
                .Where(match => match.Success)
                .Select(match => match.Groups[1].Value)];
            if (codes.Length >= nth)
            {
                return codes[nth - 1];
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"Code {nth} to {to} did not arrive among:\n{string.Join('\n', Messages.Select(Readable))}");
    }

    /// <inheritdoc />
    public void Dispose()
    {
        stopping.Cancel();
        listener.Stop();
    }

    // Undoes quoted-printable, which long lines such as those with a link are sent in.
    private string Readable(string message)
        => message.Contains("Content-Transfer-Encoding: quoted-printable", StringComparison.OrdinalIgnoreCase)
            ? Regex.Replace(Regex.Replace(message, "=\r?\n", string.Empty), "=([0-9A-F]{2})", match => ((char)Convert.ToByte(match.Groups[1].Value, 16)).ToString())
            : message;

    private async Task Accept()
    {
        try
        {
            while (true)
            {
                _ = Serve(await listener.AcceptTcpClientAsync(stopping.Token));
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task Serve(TcpClient client)
    {
        using TcpClient owned = client;
        await using NetworkStream stream = client.GetStream();
        using StreamReader reader = new(stream, Encoding.ASCII);
        await using StreamWriter writer = new(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
        await writer.WriteLineAsync("220 fake");
        while (await reader.ReadLineAsync() is { } line)
        {
            if (line.StartsWith("DATA", StringComparison.OrdinalIgnoreCase))
            {
                await writer.WriteLineAsync("354 go on");
                StringBuilder message = new();
                while (await reader.ReadLineAsync() is { } part && part != ".")
                {
                    message.AppendLine(part);
                }

                lock (messages)
                {
                    messages.Add(message.ToString());
                }

                await writer.WriteLineAsync("250 kept");
            }
            else if (line.StartsWith("QUIT", StringComparison.OrdinalIgnoreCase))
            {
                await writer.WriteLineAsync("221 bye");
                return;
            }
            else
            {
                await writer.WriteLineAsync("250 ok");
            }
        }
    }
}
