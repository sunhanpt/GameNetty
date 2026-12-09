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

// The login configuration version identifies these three gameplay inputs.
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
var effects = new Dictionary<int, BattleEffectDefinition>();
var abilities = new Dictionary<int, BattleSkillRule>();
BattleBalance battle = null;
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
        switch (value)
        {
            case BattleBalance balance: battle = balance; break;
            case BattleEffectDefinition definition: effects.Add(definition.Id, definition); break;
            case BattleSkillRule ability: abilities.Add(ability.Id, ability); break;
        }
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

ValidateSkills();
Directory.CreateDirectory(destination);
byte[] gameplayBytes = gameplay.ToArray();
byte[] challengeBytes = challenges.ToArray();
using var index = new MemoryStream();
using var header = new BinaryWriter(index);
header.Write("GNAI3");
header.Write(version);
entries.WriteTo(index);
Write("adventuredata", gameplayBytes);
Write("adventurechallenges", challengeBytes);
Write("offlinestops", stops);
Write("eventmodels", models);
Write("landprofiles", land);
Write("adventureindex", index.ToArray());
Console.WriteLine($"Adventure config: index {index.Length:N0} B, gameplay {gameplay.Length:N0} B, challenges {challenges.Length:N0} B.");

// 在写出索引前验证技能、效果和作用目标之间的引用关系。
void ValidateSkills()
{
    // 查找技能步骤引用的效果，引用无效时报告来源。
    BattleEffectDefinition GetEffect(int id, string owner) => effects.TryGetValue(id, out var value)
        ? value : throw new InvalidDataException($"{owner} refers to missing battle effect {id}.");

    // 检查战斗规则引用的效果是否具有要求的类型。
    void RequireKind(int id, BattleEffect kind, string field)
    {
        if (GetEffect(id, field).Kind != kind)
            throw new InvalidDataException($"{field} must refer to a {kind} effect.");
    }

    RequireKind(battle.RageStrikeEffectId, BattleEffect.SwordWave, nameof(battle.RageStrikeEffectId));
    RequireKind(battle.KnifePoisonEffectId, BattleEffect.Poison, nameof(battle.KnifePoisonEffectId));
    RequireKind(battle.KnifeLightningEffectId, BattleEffect.Lightning, nameof(battle.KnifeLightningEffectId));

    foreach (var effect in effects.Values)
    {
        bool periodic = effect.Kind is BattleEffect.Poison or BattleEffect.Bleed;
        if (effect.Kind == BattleEffect.None || periodic != (effect.Duration > 0))
            throw new InvalidDataException($"Invalid kind or duration on battle effect {effect.Id} ({effect.Kind}).");
    }
    foreach (var ability in abilities.Values)
    {
        if (ability.Steps.Length == 0)
            throw new InvalidDataException($"Battle skill {ability.Id} has no effects.");
        foreach (var step in ability.Steps)
        {
            var effect = GetEffect(step.EffectId, $"Battle skill {ability.Id}");
            bool affectsHero = effect.Kind is BattleEffect.Heal or BattleEffect.Rage or BattleEffect.Shield;
            if (affectsHero != (step.Target == SkillTarget.Self))
                throw new InvalidDataException($"Battle skill {ability.Id} cannot apply {effect.Kind} to {step.Target}.");
        }
    }
}

// 将打表结果写成二进制资源；内容相同时保留现有文件。
void Write(string name, byte[] bytes)
{
    string path = Path.Combine(destination, name + ".bytes");
    if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) return;
    File.WriteAllBytes(path, bytes);
}

// type 决定如何推进 input 的读指针。调用前后的字节位置之差就是这一行在正文中的长度。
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
