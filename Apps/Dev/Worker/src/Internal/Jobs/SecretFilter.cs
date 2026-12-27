namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Keeps secrets out of output that arrives in pieces, where a secret may be split between two.
/// </summary>
internal interface ISecretFilter
{
    /// <summary>Takes a piece of output.</summary>
    /// <param name="piece">The piece.</param>
    /// <returns>What can be shown; an end that may be the start of a secret is held back.</returns>
    string Pass(string piece);

    /// <summary>Gives what is still held back, once nothing more comes.</summary>
    /// <returns>The text.</returns>
    string Rest();
}

/// <inheritdoc />
/// <param name="secrets">The secrets.</param>
internal sealed class SecretFilter(IReadOnlyDictionary<string, string> secrets) : ISecretFilter
{
    private readonly Lock gate = new();

    private string held = "";

    /// <inheritdoc />
    public string Pass(string piece)
    {
        lock (gate)
        {
            string text = (held + piece).Masked(secrets);
            int start = text.Length - secrets.Values.Where(value => value.Length >= 4).Select(value => Overlap(text, value)).DefaultIfEmpty(0).Max();
            held = text[start..];
            return text[..start];
        }
    }

    /// <inheritdoc />
    public string Rest()
    {
        lock (gate)
        {
            (string text, held) = (held, "");
            return text;
        }
    }

    // How much of the end of the text is the beginning of the secret.
    private int Overlap(string text, string secret)
    {
        for (int length = Math.Min(text.Length, secret.Length - 1); length > 0; length--)
        {
            if (text.AsSpan(text.Length - length).SequenceEqual(secret.AsSpan(0, length)))
            {
                return length;
            }
        }

        return 0;
    }
}
