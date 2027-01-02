namespace Markwardt.Portal.Dev;

/// <summary>
/// Finds things for a caller, refusing what they may not see as though it were not there; only within
/// <see cref="IStore.Run{T}" />.
/// </summary>
internal interface IGuard
{
    /// <summary>A suite the caller may know of.</summary>
    /// <param name="id">The id.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    SuiteState Suite(string id, Caller caller);

    /// <summary>A product the caller may know of.</summary>
    /// <param name="id">The id.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    ProductRef Product(string id, Caller caller);

    /// <summary>A line of a product the caller may know of.</summary>
    /// <param name="id">The id.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    LineRef Line(string id, Caller caller);

    /// <summary>A change the caller may take part in, which is what anything done to one starts from.</summary>
    /// <param name="id">The id.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    ChangeRef Change(string id, Caller caller);

    /// <summary>
    /// A change the caller may read, which whoever sees the product's source may too. Only for showing it: what is done
    /// to a change takes <see cref="Change" />.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    ChangeRef Readable(string id, Caller caller);

    /// <summary>A cycle of a product whose changes the caller sees. What is done to one takes a permission more.</summary>
    /// <param name="id">The id.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    CycleRef Cycle(string id, Caller caller);

    /// <summary>A release the caller may see the notes of.</summary>
    /// <param name="id">The id.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    ReleaseRef Release(string id, Caller caller);

    /// <summary>Refuses a caller without a permission.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="caller">Who asks.</param>
    /// <param name="key">The permission or key.</param>
    /// <param name="product">The product.</param>
    void Require(SuiteState suite, Caller caller, string key, ProductData? product = null);

    /// <summary>Refuses new work on what is retired.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="line">The line.</param>
    void Active(SuiteState suite, ProductData? product = null, LineData? line = null);

    /// <summary>Refuses new work on a change of what is retired, its line included.</summary>
    /// <param name="change">The change.</param>
    void Active(ChangeRef change);

    /// <summary>Refuses a status interval that cannot be.</summary>
    /// <param name="minutes">The minutes, 0 for never.</param>
    void Interval(int minutes);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="access">The permissions.</param>
/// <param name="visits">Notes where accounts ask from.</param>
internal sealed class Guard(IStore store, IAccess access, IVisits visits) : IGuard
{
    /// <inheritdoc />
    public SuiteState Suite(string id, Caller caller)
    {
        if (store.Suite(id) is not { } suite || !access.SeesSuite(suite, caller.Id))
        {
            throw DevException.Missing("The suite");
        }

        visits.Note(suite, caller);
        return suite;
    }

    /// <inheritdoc />
    public ProductRef Product(string id, Caller caller)
    {
        foreach (SuiteState suite in store.Suites)
        {
            if (suite.Products.Find(id) is { } product && access.Sees(suite.Data, caller.Id, product))
            {
                visits.Note(suite, caller);
                return new(suite, product);
            }
        }

        throw DevException.Missing("The product");
    }

    /// <inheritdoc />
    public LineRef Line(string id, Caller caller)
    {
        foreach (SuiteState suite in store.Suites)
        {
            if (suite.Lines.Find(id) is { } line && suite.Products.Find(line.ProductId) is { } product && access.Sees(suite.Data, caller.Id, product))
            {
                visits.Note(suite, caller);
                return new(suite, product, line);
            }
        }

        throw DevException.Missing("The line");
    }

    /// <inheritdoc />
    public ChangeRef Change(string id, Caller caller)
        => Change(id, caller, PermissionKeys.Report);

    /// <inheritdoc />
    public ChangeRef Readable(string id, Caller caller)
        => Change(id, caller, PermissionKeys.SeeChanges);

    /// <inheritdoc />
    public CycleRef Cycle(string id, Caller caller)
    {
        foreach (SuiteState suite in store.Suites)
        {
            if (suite.Products.FirstOrDefault(product => product.Cycles.Any(cycle => cycle.Id == id)) is { } product && access.Has(suite.Data, caller.Id, PermissionKeys.SeeChanges, product))
            {
                visits.Note(suite, caller);
                return new(suite, product, product.Cycles.First(cycle => cycle.Id == id));
            }
        }

        throw DevException.Missing("The mission");
    }

    /// <inheritdoc />
    public ReleaseRef Release(string id, Caller caller)
    {
        foreach (SuiteState suite in store.Suites)
        {
            if (suite.Releases.Find(id) is { } release && suite.Products.Find(release.ProductId) is { } product && access.SeesReleases(suite.Data, caller.Id, product))
            {
                visits.Note(suite, caller);
                return new(suite, product, release);
            }
        }

        throw DevException.Missing("The release");
    }

    /// <inheritdoc />
    public void Require(SuiteState suite, Caller caller, string key, ProductData? product = null)
    {
        if (!access.Has(suite.Data, caller.Id, key, product))
        {
            throw DevException.Forbidden(caller.User is null ? "Log in first." : "You may not do that.");
        }
    }

    /// <inheritdoc />
    public void Active(ChangeRef change)
        => Active(change.Suite, change.Product, change.Suite.Lines.Find(change.Change.LineId));

    /// <inheritdoc />
    public void Active(SuiteState suite, ProductData? product = null, LineData? line = null)
    {
        if (suite.Data.State == LifeState.Retired)
        {
            throw new DevException("The suite is retired.");
        }

        if (product?.State == LifeState.Retired)
        {
            throw new DevException("The product is retired.");
        }

        if (line?.State == LifeState.Retired)
        {
            throw new DevException("The line is retired.");
        }
    }

    /// <inheritdoc />
    public void Interval(int minutes)
    {
        if (minutes is < 0 or > 1440)
        {
            throw new DevException("A status interval has up to 1440 minutes.");
        }
    }

    private ChangeRef Change(string id, Caller caller, string key)
    {
        foreach (SuiteState suite in store.Suites)
        {
            if (suite.Changes.Find(id) is { } change && suite.Products.Find(change.ProductId) is { } product && access.Has(suite.Data, caller.Id, key, product))
            {
                visits.Note(suite, caller);
                return new(suite, product, change);
            }
        }

        throw DevException.Missing("The change");
    }
}
