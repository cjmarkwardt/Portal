namespace Markwardt.Portal.Dev;

/// <summary>The documents of one kind, kept in memory.</summary>
internal interface IDocuments
{
    /// <summary>The kind.</summary>
    string Kind { get; }

    /// <summary>Takes a stored document.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="json">The content.</param>
    void Load(string id, string json);

    /// <summary>
    /// What differs from what is stored, of the documents used since <see cref="Settle" /> or <see cref="Rollback" />:
    /// only what was handed out, added or removed can have been altered.
    /// </summary>
    /// <returns>The writes.</returns>
    IReadOnlyList<DocumentWrite> Changes();

    /// <summary>Counts writes as stored, and nothing as used any more.</summary>
    /// <param name="writes">What <see cref="Changes" /> gave.</param>
    void Settle(IReadOnlyList<DocumentWrite> writes);

    /// <summary>Puts everything back as stored.</summary>
    void Rollback();
}

/// <summary>
/// The documents of one kind, kept in memory. Each one handed out is compared with what is stored at the end of
/// <see cref="IStore.Run{T}" />, so a condition is best given to the methods here: what it leaves out is not handed out.
/// Conditions only read.
/// </summary>
/// <param name="kind">The kind.</param>
/// <param name="key">Reads a document's identifier.</param>
internal sealed class Documents<T>(string kind, Func<T, string> key) : IDocuments, IEnumerable<T>
    where T : class
{
    private readonly Dictionary<string, T> items = [];
    private readonly Dictionary<string, string> saved = [];
    private readonly HashSet<string> used = [];

    /// <inheritdoc />
    public string Kind => kind;

    /// <summary>How many there are.</summary>
    public int Count => items.Count;

    /// <summary>The document with an identifier.</summary>
    /// <param name="id">The identifier.</param>
    /// <returns>The document, or null.</returns>
    public T? Find(string? id)
        => id is not null && items.TryGetValue(id, out T? item) ? Use(id, item) : null;

    /// <summary>All documents, only to be read: nothing altered in them through this is sure to be saved.</summary>
    /// <returns>The documents.</returns>
    public IEnumerable<T> Peek()
        => items.Values;

    /// <summary>The documents that meet a condition.</summary>
    /// <param name="condition">The condition.</param>
    /// <returns>The documents.</returns>
    public IEnumerable<T> Where(Func<T, bool> condition)
    {
        foreach ((string id, T item) in items)
        {
            if (condition(item))
            {
                yield return Use(id, item);
            }
        }
    }

    /// <summary>The first document that meets a condition.</summary>
    /// <param name="condition">The condition.</param>
    /// <returns>The document, or null.</returns>
    public T? FirstOrDefault(Func<T, bool> condition)
        => Where(condition).FirstOrDefault();

    /// <summary>Whether a document meets a condition.</summary>
    /// <param name="condition">The condition.</param>
    /// <returns>Whether one does.</returns>
    public bool Any(Func<T, bool> condition)
        => items.Values.Any(condition);

    /// <summary>Whether all documents meet a condition.</summary>
    /// <param name="condition">The condition.</param>
    /// <returns>Whether all do.</returns>
    public bool All(Func<T, bool> condition)
        => items.Values.All(condition);

    /// <summary>Adds or replaces a document.</summary>
    /// <param name="item">The document.</param>
    /// <returns>The document.</returns>
    public T Add(T item)
    {
        string id = key(item);
        items[id] = item;
        return Use(id, item);
    }

    /// <summary>Removes a document.</summary>
    /// <param name="id">The identifier.</param>
    public void Remove(string id)
    {
        if (items.Remove(id))
        {
            used.Add(id);
        }
    }

    /// <inheritdoc />
    public void Load(string id, string json)
    {
        items[id] = JsonSerializer.Deserialize<T>(json, DevJson.Options)!;
        saved[id] = json;

        // Compared once too, as an older version may have written it otherwise.
        used.Add(id);
    }

    /// <inheritdoc />
    public IReadOnlyList<DocumentWrite> Changes()
    {
        List<DocumentWrite> writes = [];
        foreach (string id in used)
        {
            string? before = saved.GetValueOrDefault(id);
            if (items.TryGetValue(id, out T? item))
            {
                string json = JsonSerializer.Serialize(item, DevJson.Options);
                if (json != before)
                {
                    writes.Add(new() { Kind = kind, Id = id, Json = json, Before = before, Item = item });
                }
            }
            else if (before is not null)
            {
                writes.Add(new() { Kind = kind, Id = id, Before = before, Item = JsonSerializer.Deserialize<T>(before, DevJson.Options)! });
            }
        }

        return writes;
    }

    /// <inheritdoc />
    public void Settle(IReadOnlyList<DocumentWrite> writes)
    {
        foreach (DocumentWrite write in writes)
        {
            if (write.Json is null)
            {
                saved.Remove(write.Id);
            }
            else
            {
                saved[write.Id] = write.Json;
            }
        }

        used.Clear();
    }

    /// <inheritdoc />
    public void Rollback()
    {
        foreach (string id in used)
        {
            if (!saved.TryGetValue(id, out string? json))
            {
                items.Remove(id);
            }
            else if (!items.TryGetValue(id, out T? item) || JsonSerializer.Serialize(item, DevJson.Options) != json)
            {
                items[id] = JsonSerializer.Deserialize<T>(json, DevJson.Options)!;
            }
        }

        used.Clear();
    }

    /// <inheritdoc />
    public IEnumerator<T> GetEnumerator()
        => Where(_ => true).GetEnumerator();

    /// <inheritdoc />
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
        => GetEnumerator();

    private T Use(string id, T item)
    {
        used.Add(id);
        return item;
    }
}

/// <summary>What <see cref="Documents{T}" /> cannot have as a method, as a property of it has the name.</summary>
internal static class DocumentsExtensions
{
    extension<T>(Documents<T> documents)
        where T : class
    {
        /// <summary>How many documents meet a condition, without handing any out.</summary>
        /// <param name="condition">The condition.</param>
        /// <returns>The number.</returns>
        public int Count(Func<T, bool> condition)
            => documents.Peek().Count(condition);
    }
}
