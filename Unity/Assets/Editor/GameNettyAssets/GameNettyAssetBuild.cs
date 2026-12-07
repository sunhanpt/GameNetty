using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using CapybaraRebuild;
using UnityEditor;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;

namespace GameNetty.Editor
{
    public static class GameNettyAssetBuild
    {
        [MenuItem("GameNetty/YooAsset/Build Content")]
        public static void Build() => BuildRelease();

        internal static string NewVersion() => DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);

        internal static string GetReleasePlatform(BuildTarget target)
        {
            string platform = target.ToString();
#if MINIGAME_SUBPLATFORM_WEIXIN
            if (platform == "MiniGame")
                return "WeixinMiniGame";
#endif
            return platform;
        }

        internal static string BuildRelease()
        {
            string version = Environment.GetEnvironmentVariable("GAMENETTY_ASSET_VERSION");
            if (string.IsNullOrWhiteSpace(version))
                version = NewVersion();
            ValidateVersion(version);

            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            string expectedTarget = Environment.GetEnvironmentVariable("GAMENETTY_EXPECTED_ASSET_TARGET");
            string releasePlatform = GetReleasePlatform(target);
            if (!string.IsNullOrEmpty(expectedTarget) && releasePlatform != expectedTarget)
                throw new InvalidOperationException($"需要构建 {expectedTarget}，当前团结发布平台为 {releasePlatform}。");

            return BuildPackage(target, AssetBundleBuilderHelper.GetDefaultBuildOutputRoot(), version,
                EBuildinFileCopyOption.ClearAndCopyAll);
        }

        internal static string BuildPackage(BuildTarget target, string outputRoot, string version, EBuildinFileCopyOption copy)
        {
            var parameters = new BuiltinBuildParameters
            {
                BuildOutputRoot = outputRoot,
                BuildinFileRoot = AssetBundleBuilderHelper.GetStreamingAssetsRoot(),
                BuildPipeline = EBuildPipeline.BuiltinBuildPipeline.ToString(),
                BuildBundleType = (int)EBuildBundleType.AssetBundle,
                BuildTarget = target,
                PackageName = GameAssets.PackageName,
                PackageVersion = version,
                FileNameStyle = EFileNameStyle.HashName,
                CompressOption = ECompressOption.LZ4,
                VerifyBuildingResult = true,
                BuildinFileCopyOption = copy
            };
            BuildResult result = new BuiltinBuildPipeline().Run(parameters, true);
            if (!result.Success)
                throw new InvalidOperationException($"{result.FailedTask}: {result.ErrorInfo}\n{result.ErrorStack}");

            AssetDatabase.Refresh();
            Debug.Log($"YooAsset {parameters.BuildTarget} {version}: {result.OutputPackageDirectory}");
            return result.OutputPackageDirectory;
        }

        internal static string CheckPackage(string directory, BuildTarget target, bool local = false)
        {
            string manifest = GetManifestPath(directory, out string version);
            byte[] manifestBytes = ReadVerifiedManifest(manifest);
            if (local)
                CheckLocalAssets(manifestBytes);

            var report = BuildReport.Deserialize(File.ReadAllText(manifest + ".report"));
            if (report?.Summary == null || report.Summary.BuildPackageName != GameAssets.PackageName ||
                report.Summary.BuildPackageVersion != version || report.Summary.BuildTarget != target ||
                report.BundleInfos == null || report.BundleInfos.Count == 0 ||
                report.BundleInfos.Count != report.Summary.AllBundleTotalCount)
                throw new InvalidDataException($"资源包缺少有效清单或构建报告。{directory}");

            using var md5 = MD5.Create();
            foreach (var bundle in report.BundleInfos)
            {
                if (bundle?.FileName == null || !Regex.IsMatch(bundle.FileName, @"\A[a-f0-9]{32}\.bundle\z"))
                    throw new InvalidDataException($"无效的 Bundle 名称。{bundle?.FileName}");
                string path = Path.Combine(directory, bundle.FileName);
                using var stream = File.OpenRead(path);
                if (stream.Length != bundle.FileSize ||
                    !BitConverter.ToString(md5.ComputeHash(stream)).Replace("-", "")
                        .Equals(Path.GetFileNameWithoutExtension(path), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Bundle 校验失败。{path}");
            }

            Debug.Log($"YooAsset {target} {version} 通过 {report.BundleInfos.Count} 个 Bundle 的校验。");
            return version;
        }

        internal static void CheckLocalManifest(string directory) =>
            CheckLocalAssets(ReadVerifiedManifest(GetManifestPath(directory, out _)));

        private static string GetManifestPath(string directory, out string version)
        {
            if (!Directory.Exists(directory))
                throw new DirectoryNotFoundException($"找不到资源包目录。{directory}");
            version = File.ReadAllText(Path.Combine(directory, $"{GameAssets.PackageName}.version")).Trim();
            ValidateVersion(version);
            return Path.Combine(directory, $"{GameAssets.PackageName}_{version}");
        }

        private static byte[] ReadVerifiedManifest(string path)
        {
            byte[] bytes = File.ReadAllBytes(path + ".bytes");
            if (!ManifestTools.VerifyManifestData(bytes, File.ReadAllText(path + ".hash").Trim()))
                throw new InvalidDataException($"资源清单哈希不匹配。{path}");
            return bytes;
        }

        private static void CheckLocalAssets(byte[] bytes)
        {
            PackageManifest manifest = ManifestTools.DeserializeFromBinary(bytes, null);
            string[] missing = GameAssets.EditorLocalRequiredLocations
                .Where(location => string.IsNullOrEmpty(manifest.TryMappingToAssetPath(location))).ToArray();
            if (missing.Length > 0)
                throw new InvalidDataException($"本地资源包 {manifest.PackageVersion} 缺少当前客户端所需资源。\n{string.Join("\n", missing)}");
        }

        private static void ValidateVersion(string version)
        {
            if (!Regex.IsMatch(version, @"\A[a-zA-Z0-9][a-zA-Z0-9._-]*\z"))
                throw new InvalidDataException($"无效的 YooAsset 版本号。{version}");
        }
    }
}
