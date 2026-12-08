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
        internal const string IndexFile = "adventureindex";
        internal const string GameplayFile = "adventuredata";
        internal const string ChallengesFile = "adventurechallenges";

        private readonly Dictionary<string, Section> sections = new Dictionary<string, Section>(StringComparer.Ordinal);
        private readonly Lazy<byte[]> gameplay;
        private readonly Lazy<byte[]> challenges;
        internal string Version { get; }
        internal IReadOnlyList<ChallengeHeader> ChallengeHeaders { get; }

        /// <summary>解析索引结构和版本。常规正文与挑战正文分别延迟到第一次访问对应记录时加载。</summary>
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

        internal int RowCount(string name) => sections[name].Rows.Length;

        /// <summary>为数组表创建按行读取的视图，仅访问具体行时才调用对应的 Luban 解码器。</summary>
        internal AdventureRows<T> Rows<T>(string name, Func<ByteBuf, T> decode) where T : class
        {
            Section section = sections[name];
            return new AdventureRows<T>(section.Rows, row => Decode(section, row, decode));
        }

        internal T Value<T>(string name, Func<ByteBuf, T> decode)
        {
            Section section = sections[name];
            if (section.Rows.Length != 1) throw new InvalidDataException($"Expected a single record for {name}.");
            return Decode(section, section.Rows[0], decode);
        }

        /// <summary>在索引指定的字节范围内解码一行，并检查解码器是否恰好读完整条记录。</summary>
        private T Decode<T>(Section section, AdventureRowIndex entry, Func<ByteBuf, T> decode)
        {
            byte[] payload = (section.Cold ? challenges : gameplay).Value;
            if (entry.Length > payload.Length - entry.Offset) throw new InvalidDataException("Adventure row lies outside its payload.");
            var buffer = new ByteBuf(payload, entry.Offset, entry.Offset + entry.Length);
            T result = decode(buffer);
            if (!buffer.Empty) throw new InvalidDataException("Adventure row length does not match its Luban decoder.");
            return result;
        }

        private static int ReadCount(BinaryReader reader, int limit)
        {
            int count = reader.ReadInt32();
            if (count < 0 || count > limit) throw new InvalidDataException("Invalid adventure index count.");
            return count;
        }

        private readonly struct Section
        {
            internal readonly AdventureRowIndex[] Rows;
            internal readonly bool Cold;
            internal Section(AdventureRowIndex[] rows, bool cold) { Rows = rows; Cold = cold; }
        }
    }

    /// <summary>一条记录在正文中的字节范围，以及可用于查找和筛选的键与分组。</summary>
    internal readonly struct AdventureRowIndex
    {
        internal readonly int Offset, Length, Key, Group;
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
        internal readonly int Id, Mode, Track, Level;
        internal readonly bool LegacyAvailable;
        internal readonly string Name;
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
