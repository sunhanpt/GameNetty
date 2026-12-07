using System.Reflection;
using System.Security.Cryptography;
using CapybaraConfig;
using Luban;

if (args.Length != 2) throw new ArgumentException("Usage: AdventureIndex <Luban output> <game asset directory>");
string source = args[0], destination = args[1];
byte[] rules = File.ReadAllBytes(Path.Combine(source, "adventurerules.bytes"));
byte[] stops = File.ReadAllBytes(Path.Combine(source, "offlinestops.bytes"));
byte[] models = File.ReadAllBytes(Path.Combine(source, "eventmodels.bytes"));
byte[] land = File.ReadAllBytes(Path.Combine(source, "landprofiles.bytes"));

// Keep the wire version compatible with the same pre-index Luban rules.
string version = Convert.ToBase64String(SHA256.HashData(
    new[] { rules, stops, models }.SelectMany(SHA256.HashData).ToArray()));
var input = new ByteBuf(rules);
if (input.ReadSize() != 1) throw new InvalidDataException("AdventureRules must be a singleton table.");

using var gameplay = new MemoryStream();
using var challenges = new MemoryStream();
using var entries = new MemoryStream();
using var directory = new BinaryWriter(entries);

// The generated bean declares fields in the same order as its binary decoder.
var fields = typeof(GameData).GetFields(BindingFlags.Public | BindingFlags.Instance)
    .OrderBy(field => field.MetadataToken).ToArray();
directory.Write(fields.Length);
foreach (var field in fields)
{
    bool array = field.FieldType.IsArray && field.FieldType != typeof(int[]);
    Type type = array ? field.FieldType.GetElementType()! : field.FieldType;
    Func<object> read = CreateReader(type, input);
    var id = type.GetField("Id");
    int count = array ? input.ReadSize() : 1;
    bool cold = type == typeof(Challenge);
    var payload = cold ? challenges : gameplay;
    directory.Write(field.Name);
    directory.Write(cold);
    directory.Write(count);
    for (int row = 0; row < count; row++)
    {
        int start = input.ReaderIndex;
        object value = read();
        int length = input.ReaderIndex - start;
        directory.Write((int)payload.Position);
        directory.Write(length);
        directory.Write(id?.GetValue(value) is int key ? key : row);
        directory.Write(value switch { Challenge c => c.Mode, Monster m => m.Group, Skill s => s.GroupId, _ => 0 });
        if (value is Challenge challenge)
        {
            directory.Write(challenge.Track);
            directory.Write(challenge.Level);
            directory.Write(challenge.LegacyAvailable ?? false);
            directory.Write(challenge.Name);
        }
        payload.Write(rules, start, length);
    }
}
if (!input.Empty) throw new InvalidDataException("The adventure index did not consume the complete Luban table.");

Directory.CreateDirectory(destination);
byte[] gameplayBytes = gameplay.ToArray();
byte[] challengeBytes = challenges.ToArray();
using var index = new MemoryStream();
using var header = new BinaryWriter(index);
header.Write("GNAI2");
header.Write(version);
header.Write(SHA256.HashData(gameplayBytes));
header.Write(SHA256.HashData(challengeBytes));
entries.WriteTo(index);
Write("adventuredata", gameplayBytes);
Write("adventurechallenges", challengeBytes);
Write("offlinestops", stops);
Write("eventmodels", models);
Write("landprofiles", land);
Write("adventureindex", index.ToArray());
Console.WriteLine($"Adventure config: index {index.Length:N0} B, gameplay {gameplay.Length:N0} B, challenges {challenges.Length:N0} B.");

void Write(string name, byte[] bytes)
{
    string path = Path.Combine(destination, name + ".bytes");
    if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) return;
    File.WriteAllBytes(path, bytes);
}

static Func<object> CreateReader(Type type, ByteBuf input)
{
    if (type == typeof(string)) return () => input.ReadString();
    if (type == typeof(int)) return () => input.ReadInt();
    if (type == typeof(int[])) return () =>
    {
        int count = input.ReadSize();
        for (int i = 0; i < count; i++) input.ReadInt();
        return count;
    };
    var constructor = type.GetConstructor(new[] { typeof(ByteBuf) })
        ?? throw new InvalidDataException($"No Luban decoder for {type.Name}.");
    object[] arguments = { input };
    return () => constructor.Invoke(arguments);
}
