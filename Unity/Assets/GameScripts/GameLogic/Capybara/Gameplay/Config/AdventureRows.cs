using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace CapybaraRebuild
{
    /// <summary>带行缓存的只读配置表。按键查找仅解码命中的记录；完整枚举会依次访问每一行。</summary>
    public sealed class AdventureRows<T> : IReadOnlyList<T> where T : class
    {
        /// <summary>每一行的正文位置与键，顺序和配置文件一致。</summary>
        private readonly AdventureRowIndex[] index;
        /// <summary>与行索引一一对应的解码结果；空位置在首次读取时填充。</summary>
        private readonly T[] cache;
        /// <summary>从单条行索引读取并构造玩法对象的委托。</summary>
        private readonly Func<AdventureRowIndex, T> decode;
        /// <summary>首次按主键查询时建立的键到行号映射。</summary>
        private readonly Lazy<Dictionary<int, int>> byKey;
        /// <summary>首次组合查询时建立的「分组、主键」到行号映射。</summary>
        private readonly Lazy<Dictionary<(int, int), int>> byGroupAndKey;
        /// <summary>分组到行号的延迟索引，同组可包含多条记录。</summary>
        private readonly Lazy<ILookup<int, int>> byGroup;

        /// <summary>构造指定配置区段的按需读取集合。</summary>
        /// <param name="index">按行号排列的正文边界与主键索引。</param>
        /// <param name="decode">给定单行的字节边界，返回该行的玩法对象。</param>
        internal AdventureRows(AdventureRowIndex[] index, Func<AdventureRowIndex, T> decode)
        {
            this.index = index;
            this.decode = decode;
            cache = new T[index.Length];
            byKey = new Lazy<Dictionary<int, int>>(() => BuildLookup(row => row.Key));
            byGroupAndKey = new Lazy<Dictionary<(int, int), int>>(() => BuildLookup(row => (row.Group, row.Key)));
            byGroup = new Lazy<ILookup<int, int>>(() => Enumerable.Range(0, Length).ToLookup(i => index[i].Group));
        }

        /// <summary>索引中的记录数量，读取数量不会解码表正文。</summary>
        public int Length => index.Length;
        /// <summary>供只读集合接口使用的记录数量。</summary>
        public int Count => Length;
        /// <summary>按表中位置读取记录。共享同一目录的调用者在锁内首次解码，之后复用该行实例。</summary>
        /// <param name="position">从 0 开始的物理行号。按业务 ID 查询时使用键索引。</param>
        public T this[int position]
        {
            get
            {
                lock (cache)
                    return cache[position] ??= decode(index[position]);
            }
        }

        /// <summary>按表顺序枚举行键，只访问索引。</summary>
        internal IEnumerable<int> Keys => index.Select(row => row.Key);
        /// <summary>检查配置集合是否包含该键。</summary>
        /// <param name="key">用于定位条目的键。</param>
        internal bool ContainsKey(int key) => byKey.Value.ContainsKey(key);
        /// <summary>按配置标识查找记录；索引未命中时返回 null。</summary>
        /// <param name="id">单表索引中的主键。</param>
        internal T ById(int id) => TryGetValue(id, out var row) ? row : null;
        /// <summary>按主键读取必须存在的记录，缺少该键时抛出异常。</summary>
        /// <param name="id">目标条目的标识。</param>
        internal T GetById(int id) => this[byKey.Value[id]];
        /// <summary>按分组和主键读取必须存在的配置记录。</summary>
        /// <param name="group">当前条目的分组。</param>
        /// <param name="id">目标条目的标识。</param>
        internal T GetByGroupAndId(int group, int id) => this[byGroupAndKey.Value[(group, id)]];
        /// <summary>尝试定位配置记录，通过输出参数返回命中的值。</summary>
        /// <param name="id">目标条目的标识。</param>
        /// <param name="row">查找成功时输出解码后的行，未命中时输出 null。</param>
        internal bool TryGetValue(int id, out T row)
        {
            row = byKey.Value.TryGetValue(id, out int position) ? this[position] : null;
            return row != null;
        }

        /// <summary>尝试定位配置记录，通过输出参数返回命中的值。</summary>
        /// <param name="key">用于定位条目的键。</param>
        /// <param name="row">查找成功时输出解码后的行，未命中时输出 null。</param>
        internal bool TryGetValue((int, int) key, out T row)
        {
            row = byGroupAndKey.Value.TryGetValue(key, out int position) ? this[position] : null;
            return row != null;
        }

        /// <summary>枚举指定分组中的配置记录。</summary>
        /// <param name="group">当前条目的分组。</param>
        internal IEnumerable<T> InGroup(int group) => byGroup.Value[group].Select(position => this[position]);
        /// <summary>按分组条件筛选配置记录。</summary>
        /// <param name="predicate">对索引值进行筛选的条件，仅命中行才会解码。</param>
        internal IEnumerable<T> WhereGroup(Func<int, bool> predicate)
        {
            for (int i = 0; i < Length; i++)
                if (predicate(index[i].Group)) yield return this[i];
        }

        /// <summary>按索引键筛选对应的配置记录。</summary>
        /// <param name="predicate">对索引值进行筛选的条件，仅命中行才会解码。</param>
        internal IEnumerable<T> WhereKey(Func<int, bool> predicate)
        {
            for (int i = 0; i < Length; i++)
                if (predicate(index[i].Key)) yield return this[i];
        }

        /// <summary>仅从行索引建立键到位置的映射，建立查找字典时无需解码正文。</summary>
        /// <param name="select">根据一行的索引选取要建立查找表的键。</param>
        private Dictionary<TKey, int> BuildLookup<TKey>(Func<AdventureRowIndex, TKey> select)
        {
            var lookup = new Dictionary<TKey, int>(Length);
            for (int i = 0; i < Length; i++)
                lookup.TryAdd(select(index[i]), i);
            return lookup;
        }

        /// <summary>按集合顺序枚举配置记录。</summary>
        public IEnumerator<T> GetEnumerator()
        {
            for (int i = 0; i < Length; i++) yield return this[i];
        }

        /// <summary>按集合顺序枚举配置记录。</summary>
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
