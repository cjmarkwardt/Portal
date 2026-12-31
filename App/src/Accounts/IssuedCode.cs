namespace Markwardt.Portal;

/// <summary>
/// A code just made: the secret for the browser that asked, and the code to mail.
/// </summary>
internal sealed record IssuedCode
{
    /// <summary>Gets the secret the browser keeps in a cookie.</summary>
    public required string Secret { get; init; }

    /// <summary>Gets the 6 digits.</summary>
    public required string Code { get; init; }
}
