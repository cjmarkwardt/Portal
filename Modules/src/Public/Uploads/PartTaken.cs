namespace Markwardt.Portal.Modules;

/// <summary>What came of a part.</summary>
/// <typeparam name="T">What the whole file is answered with.</typeparam>
public sealed record PartTaken<T>
    where T : class
{
    /// <summary>Gets how much of the file has arrived, to go on from, while it is not whole.</summary>
    public long? Received { get; init; }

    /// <summary>Gets the answer to the whole file, once it is there.</summary>
    public T? Answer { get; init; }
}
