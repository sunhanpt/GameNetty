using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Luban;

namespace CapybaraRebuild
{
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

        internal AdventureConfigIndex(byte[] bytes, Func<string, byte[]> load)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes, writable: false));
            if (reader.ReadString() != "GNAI2") throw new InvalidDataException("Unsupported adventure configuration index.");
            Version = reader.ReadString();
            byte[] gameplayHash = reader.ReadBytes(32);
            byte[] challengesHash = reader.ReadBytes(32);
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
            gameplay = new Lazy<byte[]>(() => LoadPayload(GameplayFile, gameplayHash, load), LazyThreadSafetyMode.PublicationOnly);
            challenges = new Lazy<byte[]>(() => LoadPayload(ChallengesFile, challengesHash, load), LazyThreadSafetyMode.PublicationOnly);
        }

        internal int RowCount(string name) => sections[name].Rows.Length;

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

        private T Decode<T>(Section section, AdventureRowIndex entry, Func<ByteBuf, T> decode)
        {
            byte[] payload = (section.Cold ? challenges : gameplay).Value;
            if (entry.Length > payload.Length - entry.Offset) throw new InvalidDataException("Adventure row lies outside its payload.");
            var buffer = new ByteBuf(payload, entry.Offset, entry.Offset + entry.Length);
            T result = decode(buffer);
            if (!buffer.Empty) throw new InvalidDataException("Adventure row length does not match its Luban decoder.");
            return result;
        }

        private static byte[] LoadPayload(string name, byte[] expectedHash, Func<string, byte[]> load)
        {
            byte[] payload = load(name);
            using var sha = SHA256.Create();
            if (!sha.ComputeHash(payload).SequenceEqual(expectedHash))
                throw new InvalidDataException($"Configuration content mismatch in {name}.");
            return payload;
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
