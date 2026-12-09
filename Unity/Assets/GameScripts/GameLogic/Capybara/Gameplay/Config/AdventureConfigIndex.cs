using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Luban;

namespace CapybaraRebuild
{
    /// <summary>读取冒险表目录和挑战摘要，保存每行在正文中的位置，供调用方按需解码。</summary>
    internal sealed class AdventureConfigIndex
    {
        /// <summary>记录表目录、版本及行边界的索引资源名。</summary>
        internal const string IndexFile = "adventureindex";
        /// <summary>常规玩法记录的二进制正文资源名。</summary>
        internal const string GameplayFile = "adventuredata";
        /// <summary>挑战记录的二进制正文资源名。</summary>
        internal const string ChallengesFile = "adventurechallenges";

        /// <summary>按表名保存行索引和所属正文。</summary>
        private readonly Dictionary<string, Section> sections = new Dictionary<string, Section>(StringComparer.Ordinal);
        /// <summary>首次需要常规配置行时读取的正文。</summary>
        private readonly Lazy<byte[]> gameplay;
        /// <summary>首次需要挑战配置行时读取的正文。</summary>
        private readonly Lazy<byte[]> challenges;
        /// <summary>打表时写入索引的配置版本，供客户端与服务端比对。</summary>
        internal string Version { get; }
        /// <summary>随索引读取的挑战摘要，供未加载挑战正文的入口使用。</summary>
        internal IReadOnlyList<ChallengeHeader> ChallengeHeaders { get; }

        /// <summary>解析索引结构和版本。常规正文与挑战正文分别延迟到第一次访问对应记录时加载。</summary>
        /// <param name="bytes">GNAI3 索引文件内容，含表头和行索引。</param>
        /// <param name="load">以资源名加载正文的委托；访问所属分区的记录时才调用。</param>
        internal AdventureConfigIndex(byte[] bytes, Func<string, byte[]> load)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes, writable: false));
            if (reader.ReadString() != "GNAI3") throw new InvalidDataException("Unsupported adventure configuration index.");
            Version = reader.ReadString();
            int tables = ReadCount(reader, 256);
            var headers = new List<ChallengeHeader>();
            for (int i = 0; i < tables; i++)
            {
                string name = reader.ReadString();
                bool cold = reader.ReadBoolean();
                var rows = new AdventureRowIndex[ReadCount(reader, 1000000)];
                for (int row = 0; row < rows.Length; row++)
                {
                    var entry = new AdventureRowIndex(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
                    if (entry.Offset < 0 || entry.Length <= 0) throw new InvalidDataException($"Invalid row in {name}.");
                    rows[row] = entry;
                    if (cold)
                        headers.Add(new ChallengeHeader(entry.Key, entry.Group, reader.ReadInt32(), reader.ReadInt32(),
                            reader.ReadBoolean(), reader.ReadString()));
                }
                sections.Add(name, new Section(rows, cold));
            }
            if (reader.BaseStream.Position != reader.BaseStream.Length) throw new InvalidDataException("Extra adventure index data.");
            ChallengeHeaders = headers;
            gameplay = new Lazy<byte[]>(() => load(GameplayFile), LazyThreadSafetyMode.PublicationOnly);
            challenges = new Lazy<byte[]>(() => load(ChallengesFile), LazyThreadSafetyMode.PublicationOnly);
        }

        /// <summary>返回指定区段的索引行数。</summary>
        /// <param name="name">写入索引的表名。</param>
        internal int RowCount(string name) => sections[name].Rows.Length;

        /// <summary>为数组表创建按行读取的视图，仅访问具体行时才调用对应的 Luban 解码器。</summary>
        /// <param name="name">写入索引的表名。</param>
        /// <param name="decode">从限定在本行范围内的 ByteBuf 读取配置的委托。</param>
        internal AdventureRows<T> Rows<T>(string name, Func<ByteBuf, T> decode) where T : class
        {
            Section section = sections[name];
            return new AdventureRows<T>(section.Rows, row => Decode(section, row, decode));
        }

        /// <summary>读取恰有一行的单值配置；记录数不为一时报告格式错误。</summary>
        /// <param name="name">写入索引的表名。</param>
        /// <param name="decode">从限定在本行范围内的 ByteBuf 读取配置的委托。</param>
        internal T Value<T>(string name, Func<ByteBuf, T> decode)
        {
            Section section = sections[name];
            if (section.Rows.Length != 1) throw new InvalidDataException($"Expected a single record for {name}.");
            return Decode(section, section.Rows[0], decode);
        }

        /// <summary>在索引指定的字节范围内解码一行，并检查解码器是否恰好读完整条记录。</summary>
        /// <param name="section">当前配置表的索引区段。</param>
        /// <param name="entry">包含本行字节边界、主键及分组的索引项。</param>
        /// <param name="decode">从限定在本行范围内的 ByteBuf 读取配置的委托。</param>
        private T Decode<T>(Section section, AdventureRowIndex entry, Func<ByteBuf, T> decode)
        {
            byte[] payload = (section.Cold ? challenges : gameplay).Value;
            if (entry.Length > payload.Length - entry.Offset) throw new InvalidDataException("Adventure row lies outside its payload.");
            var buffer = new ByteBuf(payload, entry.Offset, entry.Offset + entry.Length);
            T result = decode(buffer);
            if (!buffer.Empty) throw new InvalidDataException("Adventure row length does not match its Luban decoder.");
            return result;
        }

        /// <summary>读取并校验索引中声明的记录数量。</summary>
        /// <param name="reader">读取配置索引的二进制读取器。</param>
        /// <param name="limit">允许的数量上限。</param>
        private static int ReadCount(BinaryReader reader, int limit)
        {
            int count = reader.ReadInt32();
            if (count < 0 || count > limit) throw new InvalidDataException("Invalid adventure index count.");
            return count;
        }

        /// <summary>关联一张配置表的索引行及其正文所在分区。</summary>
        private readonly struct Section
        {
            /// <summary>按打表顺序排列的行边界和查找键。</summary>
            internal readonly AdventureRowIndex[] Rows;
            /// <summary>此区段的记录是否位于独立挑战正文。</summary>
            internal readonly bool Cold;
            /// <summary>保存单个索引区段的记录位置。</summary>
            /// <param name="rows">本区段记录的行索引。</param>
            /// <param name="cold">是否从独立的挑战正文取行。</param>
            internal Section(AdventureRowIndex[] rows, bool cold) { Rows = rows; Cold = cold; }
        }
    }

    /// <summary>一条记录在正文中的字节范围，以及可用于查找和筛选的键与分组。</summary>
    internal readonly struct AdventureRowIndex
    {
        /// <summary>行在所属正文中的字节偏移、字节长度，以及索引查找使用的键和分组。</summary>
        internal readonly int Offset, Length, Key, Group;
        /// <summary>记录一行配置在正文中的位置与查找键。</summary>
        /// <param name="offset">相对于所属正文起点的字节偏移。</param>
        /// <param name="length">本行正文占用的字节数。</param>
        /// <param name="key">用于定位条目的键。</param>
        /// <param name="group">当前条目的分组。</param>
        internal AdventureRowIndex(int offset, int length, int key, int group)
        {
            Offset = offset;
            Length = length;
            Key = key;
            Group = group;
        }
    }

    /// <summary>挑战列表使用的轻量摘要，允许在加载完整波次之前筛选挑战。</summary>
    internal readonly struct ChallengeHeader
    {
        /// <summary>用于组织挑战入口的配置标识、模式、线路和关卡级别。</summary>
        internal readonly int Id, Mode, Track, Level;
        /// <summary>配置中记录的历史可用标记。</summary>
        internal readonly bool LegacyAvailable;
        /// <summary>挑战入口可直接显示的名称。</summary>
        internal readonly string Name;
        /// <summary>保存挑战导航所需的摘要字段。</summary>
        /// <param name="id">目标条目的标识。</param>
        /// <param name="mode">玩法或运行模式。</param>
        /// <param name="track">挑战所属的线路。</param>
        /// <param name="level">当前等级或关卡级别。</param>
        /// <param name="legacyAvailable">配置中记录的旧进度可用标记。</param>
        /// <param name="name">写入索引的表名。</param>
        internal ChallengeHeader(int id, int mode, int track, int level, bool legacyAvailable, string name)
        {
            Id = id;
            Mode = mode;
            Track = track;
            Level = level;
            LegacyAvailable = legacyAvailable;
            Name = name;
        }
    }
}
