namespace Markwardt.Portal.Dev;

/// <summary>Finds states of files for a caller, only for those who may see the product's files.</summary>
internal interface IBrowser
{
    /// <summary>The state a target names; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="target">The target.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    Browsed Find(FileTarget target, Caller caller);
}

/// <inheritdoc />
/// <param name="guard">Finds things.</param>
internal sealed class Browser(IGuard guard) : IBrowser
{
    /// <inheritdoc />
    public Browsed Find(FileTarget target, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(target.ProductId, caller);
        guard.Require(suite, caller, PermissionKeys.SeeFiles, product);
        if (new[] { target.LineId, target.ReleaseId, target.ChangeId }.Count(id => id is not null) != 1)
        {
            throw new DevException("Name a line, a release or a change.");
        }

        TreeRef tree;
        string name;
        if (target.LineId is not null)
        {
            LineData line = suite.Lines.Find(target.LineId) is { } found && found.ProductId == product.Id ? found : throw DevException.Missing("The line");
            tree = new() { ProductId = product.Id, LineId = line.Id };
            name = product.Kind == ProductKind.Rolling ? FileName(product) : $"{FileName(product)}-{line.Major}.{line.Minor}";
        }
        else if (target.ReleaseId is not null)
        {
            ReleaseData release = suite.Releases.Find(target.ReleaseId) is { Commit: not null } found && found.ProductId == product.Id ? found : throw DevException.Missing("The release");
            tree = new() { ProductId = product.Id, Commit = release.Commit };
            name = $"{FileName(product)}-{release.Version}";
        }
        else
        {
            // Getting the source gives no sight of changes to those who may not see them.
            guard.Require(suite, caller, PermissionKeys.SeeChanges, product);
            ChangeData change = suite.Changes.Find(target.ChangeId) is { } found && found.ProductId == product.Id ? found : throw DevException.Missing("The change");
            LineData line = suite.Lines.Find(change.LineId) ?? throw new DevException("It has no line yet.");

            // A merged change's copy is gone, and what it merged as stays.
            tree = change.State is ChangeState.Merged or ChangeState.Released && change.Commit is not null
                ? new() { ProductId = product.Id, Commit = change.Commit }
                : new() { ProductId = product.Id, ChangeId = change.Id, LineId = line.Id };
            name = $"{FileName(product)}-change-{change.Number}";
        }

        return new() { Suite = suite.Ref, Tree = tree, Name = name };
    }

    // A name may hold what a file's cannot, on the computer it is downloaded to.
    private string FileName(ProductData product)
        => new([.. product.Name.Select(character => char.IsControl(character) || "/\\:*?\"<>|".Contains(character) ? '-' : character)]);
}
