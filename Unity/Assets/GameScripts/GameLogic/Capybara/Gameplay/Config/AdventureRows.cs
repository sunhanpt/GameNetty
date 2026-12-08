using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace CapybaraRebuild
{
    /// <summary>带行缓存的只读配置表。按键查找仅解码命中的记录；完整枚举会依次访问每一行。</summary>
    public sealed class AdventureRows<T> : IReadOnlyList<T> where T : class
    {
        private readonly AdventureRowIndex[] index;
        private readonly T[] cache;
        private readonly Func<AdventureRowIndex, T> decode;
        private readonly Lazy<Dictionary<int, int>> byKey;
        private readonly Lazy<Dictionary<(int, int), int>> byGroupAndKey;
        private readonly Lazy<ILookup<int, int>> byGroup;

        internal AdventureRows(AdventureRowIndex[] index, Func<AdventureRowIndex, T> decode)
        {
            this.index = index;
            this.decode = decode;
            cache = new T[index.Length];
            byKey = new Lazy<Dictionary<int, int>>(() => BuildLookup(row => row.Key));
            byGroupAndKey = new Lazy<Dictionary<(int, int), int>>(() => BuildLookup(row => (row.Group, row.Key)));
            byGroup = new Lazy<ILookup<int, int>>(() => Enumerable.Range(0, Length).ToLookup(i => index[i].Group));
        }

        public int Length => index.Length;
        public int Count => Length;
        /// <summary>按表中位置读取记录。共享同一目录的调用者在锁内首次解码，之后复用该行实例。</summary>
        public T this[int position]
        {
            get
            {
                lock (cache)
                    return cache[position] ??= decode(index[position]);
            }
        }

        internal IEnumerable<int> Keys => index.Select(row => row.Key);
        internal bool ContainsKey(int key) => byKey.Value.ContainsKey(key);
        internal T ById(int id) => TryGetValue(id, out var row) ? row : null;
        internal T GetById(int id) => this[byKey.Value[id]];
        internal T GetByGroupAndId(int group, int id) => this[byGroupAndKey.Value[(group, id)]];
        internal bool TryGetValue(int id, out T row)
        {
            row = byKey.Value.TryGetValue(id, out int position) ? this[position] : null;
            return row != null;
        }

        internal bool TryGetValue((int, int) key, out T row)
        {
            row = byGroupAndKey.Value.TryGetValue(key, out int position) ? this[position] : null;
            return row != null;
        }

        internal IEnumerable<T> InGroup(int group) => byGroup.Value[group].Select(position => this[position]);
        internal IEnumerable<T> WhereGroup(Func<int, bool> predicate)
        {
            for (int i = 0; i < Length; i++)
                if (predicate(index[i].Group)) yield return this[i];
        }

        internal IEnumerable<T> WhereKey(Func<int, bool> predicate)
        {
            for (int i = 0; i < Length; i++)
                if (predicate(index[i].Key)) yield return this[i];
        }

        /// <summary>仅从行索引建立键到位置的映射，建立查找字典时无需解码正文。</summary>
        private Dictionary<TKey, int> BuildLookup<TKey>(Func<AdventureRowIndex, TKey> select)
        {
            var lookup = new Dictionary<TKey, int>(Length);
            for (int i = 0; i < Length; i++)
                lookup.TryAdd(select(index[i]), i);
            return lookup;
        }

        public IEnumerator<T> GetEnumerator()
        {
            for (int i = 0; i < Length; i++) yield return this[i];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
