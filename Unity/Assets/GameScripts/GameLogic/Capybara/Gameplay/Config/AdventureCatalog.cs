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
    /// <summary>组合配置索引与玩法数据，提供登录校验使用的版本及按需构建的配置目录。</summary>
    public sealed class AdventureCatalog
    {
        /// <summary>本版本配置的玩法读取入口。</summary>
        private readonly Lazy<GameData> data;
        /// <summary>业务层共享的配置对象。</summary>
        public GameData Data => data.Value;
        /// <summary>该配置目录对应的打表版本。</summary>
        public string Version { get; }

        /// <summary>初始化当前版本的冒险配置入口。</summary>
        /// <param name="index">已读入的配置目录与行索引。</param>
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

        /// <summary>从本端配置来源载入索引，读取 Version 即可发起版本校验，玩法模型延后到访问 Data 时创建。</summary>
        public static AdventureCatalog Load() =>
            new AdventureCatalog(new AdventureConfigIndex(LoadFile(AdventureConfigIndex.IndexFile), LoadFile));

        /// <summary>根据配置文件名读取二进制正文。</summary>
        /// <param name="name">配置的资源名，不含 .bytes 扩展名。</param>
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
        /// <summary>统一服务端存档读写规则，包含公开字段并忽略只读属性。</summary>
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            IgnoreReadOnlyProperties = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        /// <summary>进程内按首次访问创建并共享的配置目录。</summary>
        private static readonly Lazy<AdventureCatalog> ServerCatalog = new Lazy<AdventureCatalog>(Load);
        /// <summary>服务端业务读取的共享配置入口。</summary>
        public static AdventureCatalog Server => ServerCatalog.Value;

        /// <summary>从存档或协议中的 JSON 还原业务对象。</summary>
        /// <param name="json">等待反序列化的 JSON 文本。</param>
        public static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, JsonOptions);
        /// <summary>按服务端存档序列化规则输出 JSON。</summary>
        /// <param name="value">当前操作需要读取或应用的值。</param>
        public static string Write<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);
#else
        /// <summary>从存档或协议中的 JSON 还原业务对象。</summary>
        /// <param name="json">等待反序列化的 JSON 文本。</param>
        public static T Read<T>(string json) => JsonConvert.DeserializeObject<T>(json);
#endif
    }
}
