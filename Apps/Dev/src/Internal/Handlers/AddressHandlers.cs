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
        bool isPermanent = parts is ["_", ..];
        bool isFiles = (isPermanent ? parts.Count == 4 : parts.Count is 3 or 5) && parts[^1] == "files";
        if (isFiles)
        {
            parts.RemoveAt(parts.Count - 1);
        }

        ResolvedAddress found = parts switch
        {
            ["_", "suites", string id] when !isFiles => Opened(Visible(id, caller), caller),
            ["_", "products", string id] when !isFiles => Product(id, caller),
            ["_", "lines", string id] => Line(id, caller, isFiles),
            ["_", "changes", string id] => Change(id, caller),
            ["_", "missions", string id] => Cycle(id, caller),
            ["_", "releases", string id] => Release(id, caller),
            ["_", ..] => throw DevException.Missing("The page"),
            [string name] when !isFiles && IsGit(name) => Git(Named(Visible(Bare(name), caller), "-", caller)),
            [string suite, string name] when !isFiles && IsGit(name) => Git(Named(Visible(suite, caller), Bare(name), caller)),
            [string suite] when !isFiles => Opened(Visible(suite, caller), caller),
            [string suite, string product] when !isFiles => Product(Named(Visible(suite, caller), product, caller).Product.Id, caller),
            [string suite, string product] => Line(OnlyLineId(Named(Visible(suite, caller), product, caller)), caller, isFiles),
            [string suite, string product, "changes", string number] => Change(ChangeId(Named(Visible(suite, caller), product, caller), number), caller),
            [string suite, string product, "missions", string number] => Cycle(CycleId(Named(Visible(suite, caller), product, caller), number), caller),
            [string suite, string product, "lines", string name] => Line(LineId(Named(Visible(suite, caller), product, caller), name), caller, isFiles),
            [string suite, string product, "releases", string version] => Release(ReleaseId(Named(Visible(suite, caller), product, caller), version), caller),
            _ => throw DevException.Missing("The page"),
        };

        // A rolling line's files are not below the address it is shown at.
        return !isFiles ? found
            : found with { IsFiles = true, Path = found.Kind == AddressKind.Line ? LineFiles(found.Id, caller) : $"{found.Path}/files" };
    }

    // A URL ID holds no dot, so nothing else ends as a git address does.
    private bool IsGit(string name)
        => name.EndsWith(".git", StringComparison.Ordinal);

    private string Bare(string name)
        => name[..^".git".Length];

    private ResolvedAddress Git(ProductRef item)
        => new()
        {
            Kind = AddressKind.Git,
            Id = item.Product.Id,
            SuiteId = item.Suite.Id,
            ProductId = item.Product.Id,
            Path = $"{addresses.Product(item.Suite, item.Product)}.git",
        };

    private string LineFiles(string id, Caller caller)
    {
        LineRef item = guard.Line(id, caller);
        return addresses.Files(item.Suite, item.Line);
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

    // "-" is the product with the suite's URL ID, as a single product suite's address has in the product's place.
    private ProductRef Named(SuiteState suite, string name, Caller caller)
        => (name == "-" ? suite.Products.FirstOrDefault(product => product.UrlId == suite.Data.UrlId)
            : suite.Products.FirstOrDefault(product => product.UrlId == name) ?? suite.Products.Find(name)) is { } found
            ? guard.Product(found.Id, caller)
            : throw DevException.Missing("The product");

    private string ChangeId(ProductRef item, string name)
    {
        ChangeData? change = int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            ? item.Suite.Changes.FirstOrDefault(change => change.ProductId == item.Product.Id && change.Number == number)
            : item.Suite.Changes.Find(name);
        return change?.ProductId == item.Product.Id ? change.Id : throw DevException.Missing("The change");
    }

    private string CycleId(ProductRef item, string name)
        => (int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            ? item.Product.Cycles.FirstOrDefault(cycle => cycle.Number == number)
            : item.Product.Cycles.FirstOrDefault(cycle => cycle.Id == name))?.Id
            ?? throw DevException.Missing("The mission");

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
        (SuiteState suite, ProductData product, ChangeData change) = guard.Readable(id, caller);
        return new() { Kind = AddressKind.Change, Id = change.Id, SuiteId = suite.Id, ProductId = product.Id, Path = addresses.Change(suite, change) };
    }

    private ResolvedAddress Cycle(string id, Caller caller)
    {
        (SuiteState suite, ProductData product, CycleData cycle) = guard.Cycle(id, caller);
        return new() { Kind = AddressKind.Cycle, Id = cycle.Id, SuiteId = suite.Id, ProductId = product.Id, Path = addresses.Cycle(suite, product, cycle) };
    }

    private ResolvedAddress Release(string id, Caller caller)
    {
        (SuiteState suite, ProductData product, ReleaseData release) = guard.Release(id, caller);
        return new() { Kind = AddressKind.Release, Id = release.Id, SuiteId = suite.Id, ProductId = product.Id, Path = addresses.Release(suite, release) };
    }
}
