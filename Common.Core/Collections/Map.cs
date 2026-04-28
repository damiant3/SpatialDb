using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
///////////////////////////////
namespace Common.Core.Collections;

/// <summary>
/// A hash map that implements <see cref="IDictionary{TKey,TValue}"/> without
/// throwing on null keys. Null keys are silently treated as absent — lookups
/// return <c>default</c>, adds and removes are no-ops.
/// </summary>
[JsonConverter(typeof(MapConverterFactory))]
public sealed class Map<TKey, TValue> : IDictionary<TKey, TValue>, IReadOnlyDictionary<TKey, TValue>
    where TKey : notnull
{
    const int DefaultCapacity = 4;
    const float LoadFactor = 0.75f;

    struct Entry
    {
        public int HashCode;
        public int Next;        // index of next entry in chain, -1 = end
        public TKey Key;
        public TValue Value;
    }

    int[] m_buckets;
    Entry[] m_entries;
    int m_count;
    int m_freeList;
    int m_freeCount;
    readonly IEqualityComparer<TKey> m_comparer;

    public Map() : this(DefaultCapacity, null) { }
    public Map(int capacity) : this(capacity, null) { }
    public Map(IEqualityComparer<TKey>? comparer) : this(DefaultCapacity, comparer) { }

    public Map(int capacity, IEqualityComparer<TKey>? comparer)
    {
        if (capacity < 0) capacity = DefaultCapacity;
        m_comparer = comparer ?? EqualityComparer<TKey>.Default;
        int size = GetPrime(capacity);
        m_buckets = new int[size];
        FillNeg1(m_buckets);
        m_entries = new Entry[size];
        m_freeList = -1;
    }

    public int Count => m_count - m_freeCount;
    public bool IsReadOnly => false;
    public ICollection<TKey> Keys => GetKeys();
    public ICollection<TValue> Values => GetValues();
    IEnumerable<TKey> IReadOnlyDictionary<TKey, TValue>.Keys => GetKeys();
    IEnumerable<TValue> IReadOnlyDictionary<TKey, TValue>.Values => GetValues();

    public TValue this[TKey key]
    {
        get => TryGetValue(key, out TValue? value) ? value : default!;
        set
        {
            if (key is null) return;
            Insert(key, value, overwrite: true);
        }
    }

    public bool TryGetValue(TKey key, out TValue value)
    {
        if (key is null) { value = default!; return false; }  // Damian: it ain't the maps's fault the language c#12/.net8 default is null in non-null land.  TODO: Fix when the language does.
        int i = FindEntry(key);
        if (i >= 0) { value = m_entries[i].Value; return true; }
        value = default!;
        return false;
    }

    public bool ContainsKey(TKey key)
    {
        return key is not null && FindEntry(key) >= 0;
    }

    public bool ContainsValue(TValue value)
    {
        EqualityComparer<TValue> c = EqualityComparer<TValue>.Default;
        for (int i = 0; i < m_count; i++)
            if (m_entries[i].Next >= -1 && c.Equals(m_entries[i].Value, value))
                return true;
        return false;
    }

    public void Add(TKey key, TValue value)
    {
        if (key is null) return;
        Insert(key, value, overwrite: false);
    }

    public bool Remove(TKey key)
    {
        if (key is null) return false;
        int hashCode = m_comparer.GetHashCode(key) & 0x7FFFFFFF;
        int bucket = hashCode % m_buckets.Length;
        int last = -1;
        for (int i = m_buckets[bucket]; i >= 0; i = m_entries[i].Next)
        {
            if (m_entries[i].HashCode == hashCode && m_comparer.Equals(m_entries[i].Key, key))
            {
                if (last < 0) m_buckets[bucket] = m_entries[i].Next;
                else m_entries[last].Next = m_entries[i].Next;
                m_entries[i].HashCode = -1;
                m_entries[i].Next = m_freeList;
                m_entries[i].Key = default!;
                m_entries[i].Value = default!;
                m_freeList = i;
                m_freeCount++;
                return true;
            }
            last = i;
        }
        return false;
    }

    public void Clear()
    {
        if (m_count == 0) return;
        FillNeg1(m_buckets);
        Array.Clear(m_entries, 0, m_count);
        m_count = 0;
        m_freeList = -1;
        m_freeCount = 0;
    }

    public Enumerator GetEnumerator() => new(this);
    IEnumerator<KeyValuePair<TKey, TValue>> IEnumerable<KeyValuePair<TKey, TValue>>.GetEnumerator() => new Enumerator(this);
    IEnumerator IEnumerable.GetEnumerator() => new Enumerator(this);

    // ── IDictionary<,> explicit ────────────────────────────────

    void ICollection<KeyValuePair<TKey, TValue>>.Add(KeyValuePair<TKey, TValue> item) => Add(item.Key, item.Value);
    bool ICollection<KeyValuePair<TKey, TValue>>.Remove(KeyValuePair<TKey, TValue> item) =>
        TryGetValue(item.Key, out TValue? v) && EqualityComparer<TValue>.Default.Equals(v, item.Value) && Remove(item.Key);
    bool ICollection<KeyValuePair<TKey, TValue>>.Contains(KeyValuePair<TKey, TValue> item) =>
        TryGetValue(item.Key, out TValue? v) && EqualityComparer<TValue>.Default.Equals(v, item.Value);
    void ICollection<KeyValuePair<TKey, TValue>>.CopyTo(KeyValuePair<TKey, TValue>[] array, int index)
    {
        foreach (var kv in this) array[index++] = kv;
    }

    // ── Core ───────────────────────────────────────────────────

    int FindEntry(TKey key)
    {
        int hashCode = m_comparer.GetHashCode(key) & 0x7FFFFFFF;
        for (int i = m_buckets[hashCode % m_buckets.Length]; i >= 0; i = m_entries[i].Next)
            if (m_entries[i].HashCode == hashCode && m_comparer.Equals(m_entries[i].Key, key))
                return i;
        return -1;
    }

    void Insert(TKey key, TValue value, bool overwrite)
    {
        int hashCode = m_comparer.GetHashCode(key) & 0x7FFFFFFF;
        int bucket = hashCode % m_buckets.Length;

        for (int i = m_buckets[bucket]; i >= 0; i = m_entries[i].Next)
        {
            if (m_entries[i].HashCode == hashCode && m_comparer.Equals(m_entries[i].Key, key))
            {
                if (!overwrite) throw new ArgumentException($"Key already exists: {key}");
                m_entries[i].Value = value;
                return;
            }
        }

        int index;
        if (m_freeCount > 0)
        {
            index = m_freeList;
            m_freeList = m_entries[index].Next;
            m_freeCount--;
        }
        else
        {
            if (m_count == m_entries.Length) { Resize(); bucket = hashCode % m_buckets.Length; }
            index = m_count;
            m_count++;
        }

        m_entries[index].HashCode = hashCode;
        m_entries[index].Next = m_buckets[bucket];
        m_entries[index].Key = key;
        m_entries[index].Value = value;
        m_buckets[bucket] = index;
    }

    void Resize()
    {
        int newSize = GetPrime(m_count * 2);
        int[] newBuckets = new int[newSize];
        FillNeg1(newBuckets);
        Entry[] newEntries = new Entry[newSize];
        Array.Copy(m_entries, newEntries, m_count);

        for (int i = 0; i < m_count; i++)
        {
            if (newEntries[i].HashCode < 0) continue;
            int bucket = newEntries[i].HashCode % newSize;
            newEntries[i].Next = newBuckets[bucket];
            newBuckets[bucket] = i;
        }

        m_buckets = newBuckets;
        m_entries = newEntries;
    }

    List<TKey> GetKeys()
    {
        List<TKey> keys = new(Count);
        for (int i = 0; i < m_count; i++)
            if (m_entries[i].HashCode >= 0) keys.Add(m_entries[i].Key);
        return keys;
    }

    List<TValue> GetValues()
    {
        List<TValue> values = new(Count);
        for (int i = 0; i < m_count; i++)
            if (m_entries[i].HashCode >= 0) values.Add(m_entries[i].Value);
        return values;
    }

    static void FillNeg1(int[] array)
    {
        for (int i = 0; i < array.Length; i++)
            array[i] = -1;
    }

    // ── Primes ─────────────────────────────────────────────────

    static readonly int[] Primes =
    [
        3, 7, 11, 17, 23, 29, 37, 47, 59, 71, 89, 107, 131, 163, 197, 239, 293, 353,
        431, 521, 631, 761, 919, 1103, 1327, 1597, 1931, 2333, 2801, 3371, 4049, 4861,
        5839, 7013, 8419, 10103, 12143, 14591, 17519, 21023, 25229, 30293, 36353,
        43627, 52361, 62851, 75431, 90523, 108631, 130363, 156437, 187751, 225307,
        270371, 324449, 389357, 467237, 560689, 672827, 807403, 968897, 1162687,
        1395263, 1674319, 2009191, 2411033, 2893249, 3471899, 4166287, 4999559
    ];

    static int GetPrime(int min)
    {
        foreach (int p in Primes)
            if (p >= min) return p;
        // Fallback for very large sizes
        for (int i = min | 1; ; i += 2)
            if (IsPrime(i)) return i;
    }

    static bool IsPrime(int n)
    {
        if ((n & 1) == 0) return n == 2;
        int limit = (int)Math.Sqrt(n);
        for (int d = 3; d <= limit; d += 2)
            if (n % d == 0) return false;
        return true;
    }

    // ── Enumerator ─────────────────────────────────────────────

    public struct Enumerator : IEnumerator<KeyValuePair<TKey, TValue>>
    {
        readonly Map<TKey, TValue> m_map;
        int m_index;
        KeyValuePair<TKey, TValue> m_current;

        internal Enumerator(Map<TKey, TValue> map)
        {
            m_map = map;
            m_index = 0;
            m_current = default;
        }

        public readonly KeyValuePair<TKey, TValue> Current => m_current;
        readonly object IEnumerator.Current => m_current;

        public bool MoveNext()
        {
            while (m_index < m_map.m_count)
            {
                ref Entry e = ref m_map.m_entries[m_index++];
                if (e.HashCode >= 0)
                {
                    m_current = new KeyValuePair<TKey, TValue>(e.Key, e.Value);
                    return true;
                }
            }
            m_current = default;
            return false;
        }

        public void Reset() { m_index = 0; m_current = default; }
        public void Dispose() { }
    }
}

/// <summary>
/// Handles System.Text.Json serialization for <see cref="Map{TKey,TValue}"/>
/// so it round-trips identically to <see cref="Dictionary{TKey,TValue}"/>.
/// </summary>
sealed class MapConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert)
    {
        return typeToConvert.IsGenericType
            && typeToConvert.GetGenericTypeDefinition() == typeof(Map<,>);
    }

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        Type[] args = typeToConvert.GetGenericArguments();
        Type converterType = typeof(MapConverter<,>).MakeGenericType(args);
        return (JsonConverter)Activator.CreateInstance(converterType)!;
    }

    sealed class MapConverter<TKey, TValue> : JsonConverter<Map<TKey, TValue>>
        where TKey : notnull
    {
        public override Map<TKey, TValue> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            Dictionary<TKey, TValue>? dict = JsonSerializer.Deserialize<Dictionary<TKey, TValue>>(ref reader, options);
            Map<TKey, TValue> map = new(dict?.Count ?? 0);
            if (dict is not null)
                foreach (KeyValuePair<TKey, TValue> kv in dict)
                    map[kv.Key] = kv.Value;
            return map;
        }

        public override void Write(Utf8JsonWriter writer, Map<TKey, TValue> value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            foreach (KeyValuePair<TKey, TValue> kv in value)
            {
                string keyString = kv.Key?.ToString() ?? "";
                writer.WritePropertyName(keyString);
                JsonSerializer.Serialize(writer, kv.Value, options);
            }
            writer.WriteEndObject();
        }
    }
}
