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

    /// <summary>What differs from what is stored, which then counts as stored.</summary>
    /// <returns>The writes.</returns>
    IEnumerable<DocumentWrite> Commit();

    /// <summary>Puts everything back as stored.</summary>
    void Rollback();
}

/// <inheritdoc cref="IDocuments" />
/// <param name="kind">The kind.</param>
/// <param name="key">Reads a document's identifier.</param>
internal sealed class Documents<T>(string kind, Func<T, string> key) : IDocuments, IEnumerable<T>
    where T : class
{
    private readonly Dictionary<string, T> items = [];
    private readonly Dictionary<string, string> saved = [];

    /// <inheritdoc />
    public string Kind => kind;

    /// <summary>How many there are.</summary>
    public int Count => items.Count;

    /// <summary>The document with an identifier.</summary>
    /// <param name="id">The identifier.</param>
    /// <returns>The document, or null.</returns>
    public T? Find(string? id)
        => id is null ? null : items.GetValueOrDefault(id);

    /// <summary>Adds or replaces a document.</summary>
    /// <param name="item">The document.</param>
    /// <returns>The document.</returns>
    public T Add(T item)
    {
        items[key(item)] = item;
        return item;
    }

    /// <summary>Removes a document.</summary>
    /// <param name="id">The identifier.</param>
    public void Remove(string id)
        => items.Remove(id);

    /// <inheritdoc />
    public void Load(string id, string json)
    {
        items[id] = JsonSerializer.Deserialize<T>(json, DevJson.Options)!;
        saved[id] = json;
    }

    /// <inheritdoc />
    public IEnumerable<DocumentWrite> Commit()
    {
        List<DocumentWrite> writes = [];
        foreach ((string id, T item) in items)
        {
            string json = JsonSerializer.Serialize(item, DevJson.Options);
            if (saved.GetValueOrDefault(id) != json)
            {
                saved[id] = json;
                writes.Add(new() { Kind = kind, Id = id, Json = json });
            }
        }

        foreach (string id in saved.Keys.Where(id => !items.ContainsKey(id)).ToList())
        {
            saved.Remove(id);
            writes.Add(new() { Kind = kind, Id = id });
        }

        return writes;
    }

    /// <inheritdoc />
    public void Rollback()
    {
        items.Clear();
        foreach ((string id, string json) in saved)
        {
            items[id] = JsonSerializer.Deserialize<T>(json, DevJson.Options)!;
        }
    }

    /// <inheritdoc />
    public IEnumerator<T> GetEnumerator()
        => items.Values.GetEnumerator();

    /// <inheritdoc />
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
        => GetEnumerator();
}
