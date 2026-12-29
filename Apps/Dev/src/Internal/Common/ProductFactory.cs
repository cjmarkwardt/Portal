namespace Markwardt.Portal.Dev;

/// <summary>Makes new products; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IProductFactory
{
    /// <summary>Adds a product whose repository is there, with its first line.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    void Create(SuiteState suite, NewProductData product);
}

/// <inheritdoc />
/// <param name="time">The clock.</param>
internal sealed class ProductFactory(TimeProvider time) : IProductFactory
{
    /// <inheritdoc />
    public void Create(SuiteState suite, NewProductData product)
    {
        suite.Products.Add(new() { Id = product.Id, Name = product.Name, Folder = product.Folder, Kind = product.Kind, UrlId = product.UrlId });
        LineData line = new() { Id = product.LineId, ProductId = product.Id, Created = time.GetUtcNow() };

        if (product.Kind == ProductKind.Maintained)
        {
            line.Major = product.Major;
            line.Minor = product.Minor;
        }

        suite.Lines.Add(line);

        foreach (InstructionData instruction in suite.Data.Instructions.Where(instruction => !instruction.DefaultOn))
        {
            instruction.OffLineIds.Add(product.LineId);
        }
    }
}
