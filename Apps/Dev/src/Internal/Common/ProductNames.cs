namespace Markwardt.Portal.Dev;

/// <summary>What products are called, and the folders their files are in.</summary>
internal interface IProductNames
{
    /// <summary>Checks a name, which is one no other product of the suite has.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="wanted">The name asked for.</param>
    /// <param name="productId">The product it is for, whose own name does not count, or null for a new one.</param>
    /// <returns>The name.</returns>
    /// <exception cref="DevException">It is empty, too long or taken.</exception>
    string Check(SuiteState suite, string wanted, string? productId = null);

    /// <summary>The folder of a new product: what of its name a folder can be called, not yet used in the suite.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="name">The product's first name.</param>
    /// <returns>The folder name.</returns>
    string Folder(SuiteState suite, string name);
}

/// <inheritdoc />
internal sealed class ProductNames : IProductNames
{
    // Names a computer that runs actions may not have for a folder.
    private readonly Regex reserved = new(@"^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\..*)?\z", RegexOptions.IgnoreCase);

    private readonly int longestFolder = 40;

    /// <inheritdoc />
    public string Check(SuiteState suite, string wanted, string? productId = null)
    {
        string name = wanted.Trim();
        if (name.Length is 0 or > 80)
        {
            throw new DevException("A name of up to 80 characters is needed.");
        }

        return suite.Products.Where(product => product.Id != productId).Select(product => product.Name)
            .Concat(suite.Imports.Where(import => import.Id != productId).Select(import => import.Product.Name))
            .Any(other => other.Equals(name, StringComparison.OrdinalIgnoreCase))
            ? throw new DevException("Another product of the suite has that name.")
            : name;
    }

    /// <inheritdoc />
    public string Folder(SuiteState suite, string name)
    {
        string kept = new([.. name.Where(character => char.IsLetterOrDigit(character) || character is ' ' or '.' or '_' or '-')]);
        kept = kept.TrimStart(' ', '.', '_', '-');
        kept = kept[..Math.Min(kept.Length, longestFolder)].TrimEnd(' ', '.');
        if (kept.Length == 0)
        {
            kept = "product";
        }

        HashSet<string> taken = new(
            suite.Products.Select(product => product.FolderName).Concat(suite.Imports.Select(import => import.Product.Folder)),
            StringComparer.OrdinalIgnoreCase);
        string folder = kept;
        for (int number = 2; taken.Contains(folder) || reserved.IsMatch(folder); number++)
        {
            folder = $"{kept}-{number}";
        }

        return folder;
    }
}
