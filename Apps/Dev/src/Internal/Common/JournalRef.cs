namespace Markwardt.Portal.Dev;

/// <summary>A journal: that of a line, of a major line, of a product or, naming nothing, of the suite.</summary>
/// <param name="ProductId">The product, also for one of its lines.</param>
/// <param name="Major">The number of the major line.</param>
/// <param name="LineId">The minor line.</param>
internal sealed record JournalRef(string? ProductId = null, int? Major = null, string? LineId = null);
