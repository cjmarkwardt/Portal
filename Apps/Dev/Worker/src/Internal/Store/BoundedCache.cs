namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Keeps what was worked out from things that never change, such as two commits, as long as there is room: what was
/// used longest ago goes first.
/// </summary>
/// <param name="room">How much is kept in all.</param>
/// <param name="weigh">What one takes of it.</param>
internal sealed class BoundedCache<T>(long room, Func<T, long> weigh)
{
    private readonly object gate = new();

    private readonly LinkedList<Entry> entries = new();

    private readonly Dictionary<string, LinkedListNode<Entry>> places = new(StringComparer.Ordinal);

    private long taken;

    /// <summary>Gets what is kept, or works it out, once for all who ask at the same time.</summary>
    /// <param name="key">What it comes from.</param>
    /// <param name="make">Works it out.</param>
    /// <param name="cancellation">Cancels the wait for another who works it out.</param>
    /// <returns>It.</returns>
    public async Task<T> Get(string key, Func<Task<T>> make, CancellationToken cancellation = default)
    {
        Entry entry = Find(key);
        await entry.Gate.WaitAsync(cancellation);

        try
        {
            if (!entry.IsMade)
            {
                entry.Value = await make();
                entry.IsMade = true;
                Keep(entry);
            }

            return entry.Value!;
        }
        catch
        {
            Drop(entry);
            throw;
        }
        finally
        {
            entry.Gate.Release();
        }
    }

    private Entry Find(string key)
    {
        lock (gate)
        {
            if (places.TryGetValue(key, out LinkedListNode<Entry>? place))
            {
                entries.Remove(place);
                entries.AddFirst(place);
                return place.Value;
            }

            Entry entry = new() { Key = key };
            places[key] = entries.AddFirst(entry);
            return entry;
        }
    }

    private void Keep(Entry entry)
    {
        lock (gate)
        {
            entry.Weight = weigh(entry.Value!);

            if (!places.TryGetValue(entry.Key, out LinkedListNode<Entry>? place) || place.Value != entry)
            {
                return;
            }

            taken += entry.Weight;

            // The one just made stays, however large it is. Those being made weigh nothing yet.
            for (LinkedListNode<Entry>? last = entries.Last; last is not null && taken > room;)
            {
                LinkedListNode<Entry>? before = last.Previous;

                if (last.Value != entry && last.Value.Weight > 0)
                {
                    Remove(last);
                }

                last = before;
            }
        }
    }

    // One that could not be made is made anew by whoever asks next, unless that is under way.
    private void Drop(Entry entry)
    {
        lock (gate)
        {
            if (!entry.IsMade && places.TryGetValue(entry.Key, out LinkedListNode<Entry>? place) && place.Value == entry)
            {
                Remove(place);
            }
        }
    }

    private void Remove(LinkedListNode<Entry> place)
    {
        taken -= place.Value.Weight;
        entries.Remove(place);
        places.Remove(place.Value.Key);
    }

    private sealed class Entry
    {
        public required string Key { get; init; }

        public SemaphoreSlim Gate { get; } = new(1, 1);

        public bool IsMade { get; set; }

        public T? Value { get; set; }

        public long Weight { get; set; }
    }
}
