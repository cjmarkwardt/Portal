namespace Markwardt.Portal.Dev;

/// <summary>Adds products to suites, empty or with the files of a repository elsewhere.</summary>
internal interface IProductMaker
{
    /// <summary>Refuses a starting version or repository that no product can be made with.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="startingVersion">The version a Maintained product starts at.</param>
    /// <param name="import">The repository, if any.</param>
    /// <exception cref="DevException">It has the wrong form.</exception>
    void Check(ProductKind kind, string startingVersion, ImportSource? import);

    /// <summary>Makes a product, or starts importing one.</summary>
    /// <param name="request">The product.</param>
    /// <param name="caller">Who asks.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Its identifier.</returns>
    Task<string> Make(CreateProduct request, Caller caller, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="worker">The worker.</param>
/// <param name="urlIds">The URL IDs.</param>
/// <param name="names">The names and folders.</param>
/// <param name="factory">Makes products.</param>
/// <param name="imports">Imports products.</param>
/// <param name="folders">Checks for room.</param>
internal sealed class ProductMaker(IStore store, IGuard guard, IWorkerClient worker, IUrlIds urlIds, IProductNames names, IProductFactory factory, IImports imports, ISuiteFolders folders) : IProductMaker
{
    private readonly Regex version = new(@"^([0-9]{1,6})\.([0-9]{1,6})\z");

    /// <inheritdoc />
    public void Check(ProductKind kind, string startingVersion, ImportSource? import)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new DevException("Choose a kind.");
        }

        Starting(kind, startingVersion);
        if (import is null)
        {
            return;
        }

        if (!Uri.TryCreate(import.Url.Trim(), UriKind.Absolute, out Uri? address) || address.Scheme != Uri.UriSchemeHttps || address.UserInfo.Length > 0)
        {
            throw new DevException("The address of a repository starts with https:// and holds no user name or token.");
        }

        if (import.UserName.Trim().Length > 0 && import.Token.Trim().Length == 0)
        {
            throw new DevException("Give the access token that goes with the user name.");
        }
    }

    /// <inheritdoc />
    public async Task<string> Make(CreateProduct request, Caller caller, CancellationToken cancellation = default)
    {
        Check(request.Kind, request.StartingVersion, request.Import);
        (int major, int minor) = Starting(request.Kind, request.StartingVersion);
        string productId = Ids.New();
        string lineId = Ids.New();
        NewProductData Planned(SuiteState suite)
        {
            string name = names.Check(suite, request.Name);
            return new() { Id = productId, Name = name, Folder = names.Folder(suite, name), Kind = request.Kind, UrlId = UrlId(suite, request), LineId = lineId, Major = major, Minor = minor };
        }

        if (request.Import is { } source)
        {
            // Permission first, so that only those who may add products learn of the room.
            await store.Run(() => _ = Creating(request, caller), cancellation);
            await folders.CheckRoom(DataGroups.Repositories, request.SuiteId, cancellation);
            await store.Run(
                () =>
                {
                    SuiteState suite = Creating(request, caller);
                    imports.Start(suite, new() { Id = productId, Product = Planned(suite), UserId = caller.Require().Id }, source);
                },
                cancellation);
            return productId;
        }

        // Refused now, before a repository is made for it.
        SuiteRef reference = await store.Run(
            () =>
            {
                SuiteState suite = Creating(request, caller);
                Planned(suite);
                return suite.Ref;
            },
            cancellation);
        await worker.Send(new CreateRepository { Suite = reference, ProductId = productId, LineId = lineId }, cancellation);
        await store.Run(
            () =>
            {
                SuiteState suite = Creating(request, caller);
                factory.Create(suite, Planned(suite));
            },
            cancellation);
        return productId;
    }

    private SuiteState Creating(CreateProduct request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        guard.Require(suite, caller, PermissionKeys.CreateProducts);
        guard.Active(suite);
        if (suite.Data.IsSingle && (suite.Products.Any() || suite.Imports.Any()))
        {
            throw new DevException("A single product suite has one product.");
        }

        return suite;
    }

    // The one product of a single product suite has the suite's. A product being imported holds its own already.
    private string UrlId(SuiteState suite, CreateProduct request)
        => suite.Data.IsSingle ? suite.Data.UrlId : urlIds.Choose(request.UrlId, string.Empty, value => suite.Products.Any(product => product.UrlId == value || product.Id == value) || suite.Imports.Any(import => import.Product.UrlId == value || import.Id == value));

    private (int Major, int Minor) Starting(ProductKind kind, string wanted)
    {
        // Major 0 starts at minor 1, so that its first release is 0.1.0.
        if (kind != ProductKind.Maintained || wanted.Trim().Length == 0)
        {
            return (0, 1);
        }

        return version.Match(wanted.Trim()) is { Success: true } match
            ? (int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture))
            : throw new DevException("A starting version is a major and a minor number, such as 2.3.");
    }
}
