namespace Markwardt.Portal.Dev;

/// <summary>Finds what an address of the web app names, for a viewer who may see it.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="addresses">The readable addresses.</param>
/// <param name="invites">The invite links.</param>
/// <param name="rolling">The lines nobody chooses.</param>
internal sealed class AddressHandlers(IStore store, IGuard guard, IAccess access, IAddresses addresses, IInvites invites, IRollingLines rolling) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
        => rpc.Add<ResolveAddress, ResolvedAddress>(async (request, caller, cancellation) =>
        {
            await invites.Sync(cancellation);
            return await store.Run(() => Resolve(request.Path, caller), cancellation);
        });

    // Every part takes the permanent identifier too, so that no address made of those ever stops working.
    private ResolvedAddress Resolve(string path, Caller caller)
    {
        List<string> parts = [.. path.Split('/', StringSplitOptions.RemoveEmptyEntries)];

        // Only at these depths, as a suite or a product may itself be named "files".
        bool isFiles = parts.Count is 3 or 5 or 7 && parts[^1] == "files";
        if (isFiles)
        {
            parts.RemoveAt(parts.Count - 1);
        }

        ResolvedAddress found = parts switch
        {
            ["suites", string suite] when !isFiles => Opened(Visible(suite, caller), caller),
            ["suites", string suite, "products", string product] when !isFiles => Product(Named(Visible(suite, caller), product, caller).Product.Id, caller),
            ["suites", string suite, "products", string product] => Line(OnlyLineId(Named(Visible(suite, caller), product, caller)), caller, isFiles),
            ["suites", string suite, "products", string product, "changes", string number] => Change(ChangeId(Named(Visible(suite, caller), product, caller), number), caller),
            ["suites", string suite, "products", string product, "lines", string name] => Line(LineId(Named(Visible(suite, caller), product, caller), name), caller, isFiles),
            ["suites", string suite, "products", string product, "releases", string version] => Release(ReleaseId(Named(Visible(suite, caller), product, caller), version), caller),
            ["products", string id] when !isFiles => Product(id, caller),
            ["lines", string id] => Line(id, caller, isFiles),
            ["changes", string id] => Change(id, caller),
            ["releases", string id] => Release(id, caller),
            _ => throw DevException.Missing("The page"),
        };
        return isFiles ? found with { IsFiles = true, Path = $"{found.Path}/files" } : found;
    }

    // A portal admin also sees the suites they could make themselves an owner of.
    private SuiteState Visible(string name, Caller caller)
        => (store.Suites.FirstOrDefault(suite => suite.Data.UrlId == name) ?? store.Suite(name)) is { } found
            && access.MayOpen(found, caller.User)
            ? found
            : throw DevException.Missing("The suite");

    // A single product suite opens its product, for whoever sees it: a portal admin may see the suite alone.
    private ResolvedAddress Opened(SuiteState suite, Caller caller)
        => suite.Sole is { } sole && access.Sees(suite.Data, caller.Id, sole) ? Product(sole.Id, caller) : Suite(suite);

    private ProductRef Named(SuiteState suite, string name, Caller caller)
        => (suite.Products.FirstOrDefault(product => product.UrlId == name) ?? suite.Products.Find(name)) is { } found
            ? guard.Product(found.Id, caller)
            : throw DevException.Missing("The product");

    private string ChangeId(ProductRef item, string name)
    {
        ChangeData? change = int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            ? item.Suite.Changes.FirstOrDefault(change => change.ProductId == item.Product.Id && change.Number == number)
            : item.Suite.Changes.Find(name);
        return change?.ProductId == item.Product.Id ? change.Id : throw DevException.Missing("The change");
    }

    private string LineId(ProductRef item, string name)
        => item.Suite.Lines.FirstOrDefault(line => line.ProductId == item.Product.Id && (addresses.LineName(item.Product, line) == name || line.Id == name))?.Id
            ?? throw DevException.Missing("The line");

    // Only a rolling product's files are its own; a maintained one's are those of one of its lines.
    private string OnlyLineId(ProductRef item)
        => rolling.Only(item.Suite, item.Product) ?? throw DevException.Missing("The page");

    private string ReleaseId(ProductRef item, string name)
        => (addresses.Shown(item.Suite, item.Product.Id, name) ?? item.Suite.Releases.Find(name)) is { } release && release.ProductId == item.Product.Id
            ? release.Id
            : throw DevException.Missing("The release");

    private ResolvedAddress Suite(SuiteState suite)
        => new() { Kind = AddressKind.Suite, Id = suite.Id, SuiteId = suite.Id, Path = addresses.Suite(suite) };

    private ResolvedAddress Product(string id, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(id, caller);
        return new() { Kind = AddressKind.Product, Id = product.Id, SuiteId = suite.Id, ProductId = product.Id, Path = addresses.Product(suite, product) };
    }

    // A rolling line is shown as its product; only its files are asked of the line itself.
    private ResolvedAddress Line(string id, Caller caller, bool isFiles)
    {
        (SuiteState suite, ProductData product, LineData line) = guard.Line(id, caller);
        bool isProduct = product.Kind == ProductKind.Rolling && !isFiles;
        return new() { Kind = isProduct ? AddressKind.Product : AddressKind.Line, Id = isProduct ? product.Id : line.Id, SuiteId = suite.Id, ProductId = product.Id, Path = addresses.Line(suite, line) };
    }

    private ResolvedAddress Change(string id, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(id, caller);
        return new() { Kind = AddressKind.Change, Id = change.Id, SuiteId = suite.Id, ProductId = product.Id, Path = addresses.Change(suite, change) };
    }

    private ResolvedAddress Release(string id, Caller caller)
    {
        (SuiteState suite, ProductData product, ReleaseData release) = guard.Release(id, caller);
        return new() { Kind = AddressKind.Release, Id = release.Id, SuiteId = suite.Id, ProductId = product.Id, Path = addresses.Release(suite, release) };
    }
}
