using System.IO;
using CapybaraRebuild;
using UnityEditor;
using YooAsset.Editor;

namespace GameNetty.Editor
{
    /// <summary>将收集到的工程资源路径转换为游戏使用的地址。</summary>
    public sealed class GameAssetAddress : IAddressRule
    {
        /// <summary>打包规则处理的资源根路径。</summary>
        private const string Root = "Assets/HotUpdate/";

        /// <summary>根据收集路径生成运行时资源地址。</summary>
        /// <param name="data">收集器提供的资源路径、收集目录及自定义参数。</param>
        public string GetAssetAddress(AddressRuleData data) =>
            data.AssetPath.Substring(Root.Length, data.AssetPath.Length - Root.Length - Path.GetExtension(data.AssetPath).Length);
    }

    /// <summary>定义地图资源的 Bundle 分组。</summary>
    public sealed class GameMapPackRule : IPackRule
    {
        /// <summary>根目录资源按文件分包，子目录内的地图资源按目录合包。</summary>
        /// <param name="data">收集器提供的资源路径、收集目录及自定义参数。</param>
        public PackRuleResult GetPackRuleResult(PackRuleData data)
        {
            string directory = Path.GetDirectoryName(data.AssetPath).Replace('\\', '/');
            string bundle = directory == data.CollectPath
                ? Path.ChangeExtension(data.AssetPath, null)
                : directory;
            return new PackRuleResult(bundle, DefaultPackRule.AssetBundleFileExtension);
        }
    }

    /// <summary>按游戏界面分组决定 UI 资源的 Bundle 名。</summary>
    public sealed class GameUiPackRule : IPackRule
    {
        /// <summary>按运行时使用的界面分组生成包名，使收集策略与预加载策略一致。</summary>
        /// <param name="data">收集器提供的资源路径、收集目录及自定义参数。</param>
        public PackRuleResult GetPackRuleResult(PackRuleData data)
        {
            var group = GameAssets.GetUiGroup(Path.ChangeExtension(data.AssetPath, null));
            return new PackRuleResult($"{data.CollectPath}/{group}", DefaultPackRule.AssetBundleFileExtension);
        }
    }

    /// <summary>为游戏美术资源选择 YooAsset 包名。</summary>
    public sealed class GameArtPackRule : IPackRule
    {
        /// <summary>将旅途道具图集独立分包，其他美术资源归入收集目录对应的包。</summary>
        /// <param name="data">收集器提供的资源路径、收集目录及自定义参数。</param>
        public PackRuleResult GetPackRuleResult(PackRuleData data)
        {
            string bundle = Path.GetFileNameWithoutExtension(data.AssetPath) == "JourneyPropsAtlas"
                ? Path.ChangeExtension(data.AssetPath, null)
                : data.CollectPath;
            return new PackRuleResult(bundle, DefaultPackRule.AssetBundleFileExtension);
        }
    }

    /// <summary>判断依赖资源是否应作为收集器条目。</summary>
    public sealed class GameReferenceFilter : IFilterRule
    {
        /// <summary>提供给收集器的资源类型筛选范围；具体收集条件由 IsCollectAsset 决定。</summary>
        public string FindAssetType => "All";

        /// <summary>判断资源是否应由该收集器收录。</summary>
        /// <param name="data">收集器提供的资源路径、收集目录及自定义参数。</param>
        public bool IsCollectAsset(FilterRuleData data)
        {
            if (data.CollectPath == "Assets/HotUpdate/Reference" &&
                Path.GetDirectoryName(data.AssetPath).Replace('\\', '/') != data.CollectPath)
                return false;

            bool isSprite = AssetImporter.GetAtPath(data.AssetPath) is TextureImporter texture &&
                texture.textureType == TextureImporterType.Sprite;
            return isSprite == (data.UserData == "sprite");
        }
    }

    /// <summary>定义被引用资源的 Bundle 分组。</summary>
    public sealed class GameReferencePackRule : IPackRule
    {
        /// <summary>Shader 与字体各自分包，其他引用资源按所在目录合包。</summary>
        /// <param name="data">收集器提供的资源路径、收集目录及自定义参数。</param>
        public PackRuleResult GetPackRuleResult(PackRuleData data)
        {
            string path = data.AssetPath;
            string bundle = Path.GetExtension(path) == ".shader" || AssetImporter.GetAtPath(path) is TrueTypeFontImporter
                ? Path.ChangeExtension(path, null)
                : Path.GetDirectoryName(path).Replace('\\', '/');
            return new PackRuleResult(bundle, DefaultPackRule.AssetBundleFileExtension);
        }
    }
}
