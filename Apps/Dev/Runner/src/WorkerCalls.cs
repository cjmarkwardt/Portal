namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// What a worker on this computer is asked over its socket.
/// </summary>
internal interface IWorkerCalls
{
    /// <summary>Sends a request.</summary>
    /// <typeparam name="TResponse">What it is answered with.</typeparam>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The answer.</returns>
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default);

    /// <summary>Gives the worker content as it arrives, without keeping it here.</summary>
    /// <param name="path">Where it is posted.</param>
    /// <param name="about">What it is, which goes ahead of it.</param>
    /// <param name="content">The content.</param>
    /// <param name="cancellation">Cancels the giving.</param>
    /// <returns>A task that completes once the worker has it.</returns>
    /// <exception cref="IOException">It could not be read, or the worker did not take it.</exception>
    Task Give(string path, object about, Stream content, CancellationToken cancellation = default);

    /// <summary>Reads a part of what the worker has to send.</summary>
    /// <param name="request">Which.</param>
    /// <param name="cancellation">Cancels the reading.</param>
    /// <returns>The bytes.</returns>
    Task<ReadOnlyMemory<byte>> Read(ReadPart request, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="connect">Gives what reaches the worker.</param>
internal sealed class WorkerCalls(Func<CancellationToken, Task<HttpClient>> connect) : IWorkerCalls
{
    /// <inheritdoc />
    public async Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default)
    {
        HttpClient client = await connect(cancellation);
        using HttpResponseMessage response = await client.PostAsync(WorkerEnvironment.Rpc + request.GetType().Name, JsonContent.Create(request, request.GetType(), options: DevJson.Options), cancellation);
        if (!response.IsSuccessStatusCode)
        {
            throw new IOException($"The local worker failed: {await response.Content.ReadAsStringAsync(cancellation)}");
        }

        return await response.Content.ReadFromJsonAsync<TResponse>(DevJson.Options, cancellation)
            ?? throw new IOException("The local worker answered with nothing.");
    }

    /// <inheritdoc />
    public async Task Give(string path, object about, Stream content, CancellationToken cancellation = default)
    {
        HttpClient client = await connect(cancellation);
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(about, about.GetType(), DevJson.Options);
        byte[] head = new byte[4 + json.Length];
        BinaryPrimitives.WriteInt32BigEndian(head, json.Length);
        json.CopyTo(head, 4);
        using Framed body = new(head, content);
        HttpResponseMessage response;
        try
        {
            response = await client.PostAsync(path, body, cancellation);
        }
        catch (HttpRequestException exception)
        {
            throw new IOException($"The files could not be passed on: {(exception.InnerException ?? exception).Message}", exception);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new IOException($"The local worker failed: {await response.Content.ReadAsStringAsync(cancellation)}");
            }
        }
    }

    /// <inheritdoc />
    public async Task<ReadOnlyMemory<byte>> Read(ReadPart request, CancellationToken cancellation = default)
    {
        HttpClient client = await connect(cancellation);
        using HttpResponseMessage response = await client.PostAsync(WorkerEnvironment.Part, JsonContent.Create(request, options: DevJson.Options), cancellation);
        byte[] bytes = response.IsSuccessStatusCode ? await response.Content.ReadAsByteArrayAsync(cancellation) : [];
        return bytes.Length == request.Length ? bytes : throw new IOException("What was to be sent is no longer there.");
    }

    private sealed class Framed(byte[] head, Stream content) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
        {
            await stream.WriteAsync(head, cancellationToken);
            await content.CopyToAsync(stream, cancellationToken);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
