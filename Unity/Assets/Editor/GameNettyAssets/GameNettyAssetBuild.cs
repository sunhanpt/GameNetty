using System;
using System.Globalization;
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
        public static void Build()
        {
            string version = Environment.GetEnvironmentVariable("GAMENETTY_ASSET_VERSION");
            if (string.IsNullOrWhiteSpace(version))
                version = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
            if (!Regex.IsMatch(version, @"\A[a-zA-Z0-9][a-zA-Z0-9._-]*\z"))
                throw new ArgumentException("GAMENETTY_ASSET_VERSION 格式无效。");

            var parameters = new BuiltinBuildParameters
            {
                BuildOutputRoot = AssetBundleBuilderHelper.GetDefaultBuildOutputRoot(),
                BuildinFileRoot = AssetBundleBuilderHelper.GetStreamingAssetsRoot(),
                BuildPipeline = EBuildPipeline.BuiltinBuildPipeline.ToString(),
                BuildBundleType = (int)EBuildBundleType.AssetBundle,
                BuildTarget = EditorUserBuildSettings.activeBuildTarget,
                PackageName = GameAssets.PackageName,
                PackageVersion = version,
                FileNameStyle = EFileNameStyle.HashName,
                CompressOption = ECompressOption.LZ4,
                VerifyBuildingResult = true,
                BuildinFileCopyOption = EBuildinFileCopyOption.ClearAndCopyAll
            };
            BuildResult result = new BuiltinBuildPipeline().Run(parameters, true);
            if (!result.Success)
                throw new InvalidOperationException($"{result.FailedTask}: {result.ErrorInfo}\n{result.ErrorStack}");

            AssetDatabase.Refresh();
            Debug.Log($"YooAsset {parameters.BuildTarget} {version}: {result.OutputPackageDirectory}");
        }
    }
}
