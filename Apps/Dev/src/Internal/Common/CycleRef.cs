namespace Markwardt.Portal.Dev;

/// <summary>A cycle with its product.</summary>
internal sealed record CycleRef(SuiteState Suite, ProductData Product, CycleData Cycle);
