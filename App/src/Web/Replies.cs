namespace Markwardt.Portal;

/// <summary>
/// The answers the portal's API gives.
/// </summary>
internal static class Replies
{
    /// <summary>Says that something was done.</summary>
    public static IResult Done(string? message = null, bool isError = false, string? url = null, string? link = null, bool code = false)
        => Results.Json(new Reply { Message = message, IsError = isError, Url = url, Link = link, NeedsCode = code });

    /// <summary>Refuses a request with a reason.</summary>
    public static IResult Refused(string reason, int status = StatusCodes.Status400BadRequest)
        => Results.Json(new Failure { Error = reason }, statusCode: status);
}
