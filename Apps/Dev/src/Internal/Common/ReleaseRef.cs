namespace Markwardt.Portal.Dev;

/// <summary>A release with its product.</summary>
internal sealed record ReleaseRef(SuiteState Suite, ProductData Product, ReleaseData Release);
