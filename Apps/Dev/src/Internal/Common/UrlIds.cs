namespace Markwardt.Portal.Dev;

/// <summary>
/// The identifiers addresses name suites and products by, which people choose and change. Records refer to each other
/// by permanent identifiers, never by these.
/// </summary>
internal interface IUrlIds
{
    /// <summary>The identifier to use for one that is wanted.</summary>
    /// <param name="wanted">What was asked for, or empty for a generated one.</param>
    /// <param name="current">What is used now, which may stay whatever its form.</param>
    /// <param name="isTaken">
    /// Whether another already has an identifier, as its own or as its permanent one: addresses are looked up by both, so
    /// one must never pose as something else's.
    /// </param>
    /// <returns>The identifier.</returns>
    /// <exception cref="DevException">It has the wrong form or is taken.</exception>
    string Choose(string wanted, string current, Func<string, bool> isTaken);

    /// <summary>Gives a loaded suite and its products what they lack, or what another has taken meanwhile.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="others">Every loaded suite.</param>
    /// <returns>Whether the suite's identifier was taken and has been replaced.</returns>
    bool Settle(SuiteState suite, IEnumerable<SuiteState> others);
}

/// <inheritdoc />
internal sealed class UrlIds : IUrlIds
{
    private readonly Regex form = new(@"^[a-z0-9](?:[a-z0-9-]{0,38}[a-z0-9])?\z");

    /// <inheritdoc />
    public string Choose(string wanted, string current, Func<string, bool> isTaken)
    {
        string id = wanted.Trim().ToLowerInvariant();
        if (id.Length == 0)
        {
            return Ids.New();
        }

        if (id == current)
        {
            return id;
        }

        if (!form.IsMatch(id))
        {
            throw new DevException("A URL ID is up to 40 lowercase letters, digits and inner hyphens.");
        }

        return isTaken(id) ? throw new DevException("That URL ID is taken.") : id;
    }

    /// <inheritdoc />
    public bool Settle(SuiteState suite, IEnumerable<SuiteState> others)
    {
        SuiteData data = suite.Data;
        bool isTaken = data.UrlId.Length > 0 && others.Any(other => other.Id != suite.Id && other.Data.UrlId == data.UrlId);
        if (data.UrlId.Length == 0 || isTaken)
        {
            data.UrlId = Ids.New();
        }

        // The one product of a single product suite shares the suite's.
        if (suite.Sole is { } sole && suite.Products.All(other => other == sole || other.UrlId != data.UrlId))
        {
            sole.UrlId = data.UrlId;
        }

        HashSet<string> used = [];
        foreach (ProductData product in suite.Products)
        {
            if (product.UrlId.Length == 0 || !used.Add(product.UrlId))
            {
                product.UrlId = Ids.New();
                used.Add(product.UrlId);
            }

            product.NextNumber = Math.Max(product.NextNumber, suite.Changes.Where(change => change.ProductId == product.Id).Select(change => change.Number).DefaultIfEmpty().Max());
        }

        return isTaken;
    }
}
