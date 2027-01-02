namespace Markwardt.Portal.Dev;

/// <summary>The repositories git may clone, by what their addresses name; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IGitRepositories
{
    /// <summary>
    /// What a clone of a product is given, for a caller who gets its source. Nothing tells a product that is not there
    /// from one the caller does not get.
    /// </summary>
    /// <param name="suite">What names the suite.</param>
    /// <param name="product">What names the product, <c>-</c> or null for the one with the suite's URL ID.</param>
    /// <param name="caller">Who asks, which <see cref="IAccess.Apply" /> was given.</param>
    /// <returns>The view, or null.</returns>
    GitView? Find(string suite, string? product, Caller caller);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="access">The permissions.</param>
/// <param name="addresses">Names lines and releases.</param>
/// <param name="visits">Notes where accounts ask from.</param>
internal sealed class GitRepositories(IStore store, IAccess access, IAddresses addresses, IVisits visits) : IGitRepositories
{
    /// <inheritdoc />
    public GitView? Find(string suite, string? product, Caller caller)
    {
        SuiteState? found = store.Suites.FirstOrDefault(item => item.Data.UrlId == suite) ?? store.Suite(suite);
        if (found is null)
        {
            return null;
        }

        ProductData? item = product is null or "-" ? found.Products.FirstOrDefault(other => other.UrlId == found.Data.UrlId)
            : found.Products.FirstOrDefault(other => other.UrlId == product) ?? found.Products.Find(product);
        if (item is null || !access.Has(found.Data, caller.Id, PermissionKeys.SeeFiles, item))
        {
            return null;
        }

        visits.Note(found, caller);
        return View(found, item);
    }

    // The repository knows lines and changes by their identifiers, and its other refs are nobody's business.
    private GitView View(SuiteState suite, ProductData product)
    {
        List<LineData> lines = [.. suite.Lines.Where(line => line.ProductId == product.Id)
            .OrderByDescending(line => line.State == LifeState.Active).ThenByDescending(line => line.Major).ThenByDescending(line => line.Minor)];
        List<GitRef> refs = [.. lines.Select(line => new GitRef { Name = $"refs/heads/{addresses.LineName(product, line)}", LineId = line.Id })];
        refs.AddRange(suite.Changes.Peek().Where(change => change.ProductId == product.Id && change.State is not (ChangeState.Merged or ChangeState.Released))
            .Select(change => new GitRef { Name = $"refs/heads/changes/{change.Number}", ChangeId = change.Id }));
        refs.AddRange(suite.Releases.Peek().Where(release => release.ProductId == product.Id && release.IsPublished)
            .Select(release => release.Version).Distinct()
            .Select(version => addresses.Shown(suite, product.Id, version)!)
            .Where(release => release.Commit is not null)
            .Select(release => new GitRef { Name = $"refs/tags/{release.Version}", Commit = release.Commit }));
        return new() { Suite = suite.Ref, ProductId = product.Id, Head = lines.Count > 0 ? addresses.LineName(product, lines[0]) : "main", Refs = refs };
    }
}
