namespace Markwardt.Portal.Dev;

/// <summary>A change with its product.</summary>
internal sealed record ChangeRef(SuiteState Suite, ProductData Product, ChangeData Change);
