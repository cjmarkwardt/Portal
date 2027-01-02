namespace Markwardt.Portal.Dev;

/// <summary>
/// The readable addresses of things within Dev, each inside the one above it. Only within <see cref="IStore.Run{T}" />.
/// What is stored or given to other programs uses permanent identifiers instead, so that renaming breaks none of it.
/// A URL ID cannot hold an underscore, so Dev's own pages, under <c>_/</c>, take none of them.
/// </summary>
internal interface IAddresses
{
    /// <summary>A suite's.</summary>
    /// <param name="suite">The suite.</param>
    /// <returns>The path.</returns>
    string Suite(SuiteState suite);

    /// <summary>A product's, which for the one a single product suite shows is the suite's.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <returns>The path.</returns>
    string Product(SuiteState suite, ProductData product);

    /// <summary>A change's, by its number.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <returns>The path.</returns>
    string Change(SuiteState suite, ChangeData change);

    /// <summary>A cycle's, by its number.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="cycle">The cycle.</param>
    /// <returns>The path.</returns>
    string Cycle(SuiteState suite, ProductData product, CycleData cycle);

    /// <summary>A line's, by its version. A rolling product's line has no page of its own, so it is the product's.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="line">The line.</param>
    /// <returns>The path.</returns>
    string Line(SuiteState suite, LineData line);

    /// <summary>A line's files, which a rolling product has below itself.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="line">The line.</param>
    /// <returns>The path.</returns>
    string Files(SuiteState suite, LineData line);

    /// <summary>A release's, by its version, unless that version's address opens another.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <returns>The path.</returns>
    string Release(SuiteState suite, ReleaseData release);

    /// <summary>What names a line below its product.</summary>
    /// <param name="product">The product.</param>
    /// <param name="line">The line.</param>
    /// <returns>The part of the path.</returns>
    string LineName(ProductData product, LineData line);

    /// <summary>The release a version's address opens: the one that came out, else the newest attempt.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="version">The version.</param>
    /// <returns>The release, or null.</returns>
    ReleaseData? Shown(SuiteState suite, string productId, string version);
}

/// <inheritdoc />
internal sealed class Addresses : IAddresses
{
    /// <inheritdoc />
    public string Suite(SuiteState suite)
        => suite.Data.UrlId;

    /// <inheritdoc />
    public string Product(SuiteState suite, ProductData product)
        => suite.Sole?.Id == product.Id ? Suite(suite) : $"{Suite(suite)}/{product.UrlId}";

    /// <inheritdoc />
    public string Change(SuiteState suite, ChangeData change)
        => $"{Under(suite, suite.Products.Find(change.ProductId)!)}/changes/{change.Number}";

    /// <inheritdoc />
    public string Cycle(SuiteState suite, ProductData product, CycleData cycle)
        => $"{Under(suite, product)}/missions/{cycle.Number}";

    /// <inheritdoc />
    public string Line(SuiteState suite, LineData line)
    {
        ProductData product = suite.Products.Find(line.ProductId)!;
        return product.Kind == ProductKind.Rolling ? Product(suite, product) : $"{Under(suite, product)}/lines/{LineName(product, line)}";
    }

    /// <inheritdoc />
    public string Files(SuiteState suite, LineData line)
    {
        ProductData product = suite.Products.Find(line.ProductId)!;
        return product.Kind == ProductKind.Rolling ? $"{Under(suite, product)}/files" : $"{Line(suite, line)}/files";
    }

    /// <inheritdoc />
    public string Release(SuiteState suite, ReleaseData release)
        => Shown(suite, release.ProductId, release.Version)?.Id == release.Id
            ? $"{Under(suite, suite.Products.Find(release.ProductId)!)}/releases/{release.Version}"
            : $"_/releases/{release.Id}";

    /// <inheritdoc />
    public string LineName(ProductData product, LineData line)
        => product.Kind == ProductKind.Rolling ? "main" : $"{line.Major}.{line.Minor}";

    /// <inheritdoc />
    public ReleaseData? Shown(SuiteState suite, string productId, string version)
        => suite.Releases.Find(suite.Releases.Peek().Where(release => release.ProductId == productId && release.Version == version)
            .OrderByDescending(release => release.IsPublished).ThenByDescending(release => release.Time).FirstOrDefault()?.Id);

    // What is below a product names it, so where that is the suite's one product "-" stands in its place.
    private string Under(SuiteState suite, ProductData product)
        => $"{Suite(suite)}/{(suite.Sole?.Id == product.Id && product.UrlId == suite.Data.UrlId ? "-" : product.UrlId)}";
}
