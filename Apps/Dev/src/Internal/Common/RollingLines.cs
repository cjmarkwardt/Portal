namespace Markwardt.Portal.Dev;

/// <summary>
/// A rolling product is its one line: nobody chooses it, so what needs a line gets that one. Only within
/// <see cref="IStore.Run{T}" />.
/// </summary>
internal interface IRollingLines
{
    /// <summary>The line of a rolling product.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <returns>Its identifier, or null for a maintained product, whose lines are chosen.</returns>
    string? Only(SuiteState suite, ProductData product);

    /// <summary>Puts the changes of rolling products that have no line on theirs.</summary>
    /// <param name="suite">The suite.</param>
    void Fill(SuiteState suite);
}

/// <inheritdoc />
internal sealed class RollingLines : IRollingLines
{
    /// <inheritdoc />
    public string? Only(SuiteState suite, ProductData product)
        => product.Kind == ProductKind.Rolling ? suite.Lines.FirstOrDefault(line => line.ProductId == product.Id)?.Id : null;

    /// <inheritdoc />
    public void Fill(SuiteState suite)
    {
        foreach (ChangeData change in suite.Changes.Where(change => change.LineId is null))
        {
            if (suite.Products.Find(change.ProductId) is { } product)
            {
                change.LineId = Only(suite, product);
            }
        }
    }
}
