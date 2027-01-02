namespace Markwardt.Portal.Dev;

/// <summary>What every web endpoint does with its request.</summary>
internal interface IWeb
{
    /// <summary>Who asks, as the portal says.</summary>
    /// <param name="context">The request.</param>
    /// <returns>The result.</returns>
    Caller Caller(HttpContext context);

    /// <summary>Answers a request, turning what a user should hear into <c>{"error":"..."}</c>.</summary>
    /// <param name="context">The request.</param>
    /// <param name="handle">Does the work.</param>
    /// <param name="isRunner">Whether a runner asks, which tries again by itself what is refused only for now.</param>
    /// <returns>The result.</returns>
    Task<IResult> Answer(HttpContext context, Func<Task<IResult>> handle, bool isRunner = false);

    /// <summary>Requires the header that other sites cannot send.</summary>
    /// <param name="context">The request.</param>
    void RequireOwnPage(HttpContext context);

    /// <summary>Lifts the server's limit on a request's size up to another.</summary>
    /// <param name="context">The request.</param>
    /// <param name="bytes">The size in bytes.</param>
    void Allow(HttpContext context, long bytes);
}

/// <inheritdoc />
/// <param name="access">Takes on the role the caller asks to be seen with.</param>
/// <param name="portal">Hashes addresses, which are kept no other way.</param>
/// <param name="logger">Reports what went wrong.</param>
internal sealed class Web(IAccess access, [FromKeyedServices(DevModule.Key)] IPortal portal, ILogger<Web> logger) : IWeb
{
    /// <inheritdoc />
    public Caller Caller(HttpContext context)
    {
        PortalIdentity identity = context.PortalIdentity ?? throw new DevException("The request did not come through the portal.");
        IPAddress? address = context.Connection.RemoteIpAddress;
        Caller caller = new()
        {
            User = identity.User,
            AppUrl = identity.AppUrl,
            PortalUrl = identity.PortalUrl,
            Assumption = Assumption.Read(context.Request.Cookies[DevRoutes.AssumptionCookie]),
            Address = address is null || IPAddress.IsLoopback(address) ? null : portal.Addresses.Hash(address),
        };

        // Not async, so this holds for the rest of the request.
        access.Apply(caller);
        return caller;
    }

    /// <inheritdoc />
    public async Task<IResult> Answer(HttpContext context, Func<Task<IResult>> handle, bool isRunner = false)
    {
        try
        {
            return await handle();
        }
        catch (DevException exception)
        {
            // A runner sends again what is refused only for now, while a person is told.
            return Error(exception.Message, exception.IsPassing && !isRunner ? StatusCodes.Status400BadRequest : exception.Status);
        }
        catch (PartException exception)
        {
            return Error(exception.Message, exception.Status);
        }
        catch (JsonException)
        {
            return Error("The request is not understood.", StatusCodes.Status400BadRequest);
        }
        catch (BadHttpRequestException exception)
        {
            return Error("The request is not accepted.", exception.StatusCode);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "The request {Path} failed.", context.Request.Path);
            return Error("Something went wrong on the server.", StatusCodes.Status500InternalServerError);
        }
    }

    /// <inheritdoc />
    public void RequireOwnPage(HttpContext context)
    {
        if (!context.Request.Headers.ContainsKey(DevRoutes.Header))
        {
            throw DevException.Forbidden("The request must come from Dev's own pages.");
        }
    }

    /// <inheritdoc />
    public void Allow(HttpContext context, long bytes)
    {
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
        {
            feature.MaxRequestBodySize = bytes;
        }
    }

    private IResult Error(string message, int status)
        => Results.Json(new Dictionary<string, string> { ["error"] = message }, DevJson.Options, statusCode: status);
}
