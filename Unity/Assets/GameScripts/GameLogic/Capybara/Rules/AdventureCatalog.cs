using System;
using System.IO;
using System.Threading;
using Luban;
using Config = CapybaraConfig;
#if CAPYBARA_SERVER
using System.Text.Json;
#else
using Newtonsoft.Json;
using UnityEngine;
#endif

namespace CapybaraRebuild
{
    public sealed class AdventureCatalog
    {
        private readonly Lazy<GameData> data;
        public GameData Data => data.Value;
        public string Version { get; }

        private AdventureCatalog(AdventureConfigIndex index)
        {
            Version = index.Version;
            if (index.RowCount(nameof(Config.GameData.Chapters)) == 0)
                throw new InvalidDataException("The Capybara chapter catalog is empty.");
            data = new Lazy<GameData>(() => AdventureConfigMapping.Create(index,
                new Config.OfflineStops(new ByteBuf(LoadFile("offlinestops"))).Data,
                new Config.EventModels(new ByteBuf(LoadFile("eventmodels"))).Data),
                LazyThreadSafetyMode.PublicationOnly);
        }

        public static AdventureCatalog Load() =>
            new AdventureCatalog(new AdventureConfigIndex(LoadFile(AdventureConfigIndex.IndexFile), LoadFile));

        private static byte[] LoadFile(string name)
        {
#if CAPYBARA_SERVER
            using Stream resource = typeof(AdventureCatalog).Assembly.GetManifestResourceStream(name + ".bytes")
                ?? throw new FileNotFoundException(name + ".bytes");
            using var buffer = new MemoryStream();
            resource.CopyTo(buffer);
            return buffer.ToArray();
#else
            var asset = GameAssets.Load<TextAsset>(GameAssets.AdventureConfigRoot + name);
            if (asset == null) throw new FileNotFoundException(name + ".bytes");
            return asset.bytes;
#endif
        }

#if CAPYBARA_SERVER
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            IgnoreReadOnlyProperties = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private static readonly Lazy<AdventureCatalog> ServerCatalog = new Lazy<AdventureCatalog>(Load);
        public static AdventureCatalog Server => ServerCatalog.Value;

        public static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, JsonOptions);
        public static string Write<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);
#else
        public static T Read<T>(string json) => JsonConvert.DeserializeObject<T>(json);
#endif
    }
}
