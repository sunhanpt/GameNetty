using System.IO;
using CapybaraRebuild;
using UnityEditor;
using YooAsset.Editor;

namespace GameNetty.Editor
{
    public sealed class GameAssetAddress : IAddressRule
    {
        private const string Root = "Assets/HotUpdate/";

        public string GetAssetAddress(AddressRuleData data) =>
            data.AssetPath.Substring(Root.Length, data.AssetPath.Length - Root.Length - Path.GetExtension(data.AssetPath).Length);
    }

    public sealed class GameMapPackRule : IPackRule
    {
        public PackRuleResult GetPackRuleResult(PackRuleData data)
        {
            string directory = Path.GetDirectoryName(data.AssetPath).Replace('\\', '/');
            string bundle = directory == data.CollectPath
                ? Path.ChangeExtension(data.AssetPath, null)
                : directory;
            return new PackRuleResult(bundle, DefaultPackRule.AssetBundleFileExtension);
        }
    }

    public sealed class GameUiPackRule : IPackRule
    {
        public PackRuleResult GetPackRuleResult(PackRuleData data)
        {
            var group = GameAssets.GetUiGroup(Path.ChangeExtension(data.AssetPath, null));
            return new PackRuleResult($"{data.CollectPath}/{group}", DefaultPackRule.AssetBundleFileExtension);
        }
    }

    public sealed class GameArtPackRule : IPackRule
    {
        public PackRuleResult GetPackRuleResult(PackRuleData data)
        {
            string bundle = Path.GetFileNameWithoutExtension(data.AssetPath) == "JourneyPropsAtlas"
                ? Path.ChangeExtension(data.AssetPath, null)
                : data.CollectPath;
            return new PackRuleResult(bundle, DefaultPackRule.AssetBundleFileExtension);
        }
    }

    public sealed class GameReferenceFilter : IFilterRule
    {
        public string FindAssetType => "All";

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

    public sealed class GameReferencePackRule : IPackRule
    {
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
