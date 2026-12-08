using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using YooAsset;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace CapybaraRebuild
{
    public static partial class GameAssets
    {
        private enum DeliveryMode { Local, Host, Web, WeixinRemote }
        private static DeliveryMode deliveryMode;
        internal static bool StreamsAssets => deliveryMode != DeliveryMode.Local;
        private static bool UsesAsyncAssetHandles => deliveryMode is DeliveryMode.Web or DeliveryMode.WeixinRemote;
        internal static bool SupportsBackgroundDownloads => deliveryMode is DeliveryMode.Host or DeliveryMode.WeixinRemote;

        private static Task EnsureInitializedAsync() => Retryable(ref initialization, InitializeAsync);

#if UNITY_EDITOR
        public const string EditorLocalPackageKey = "GameNetty.YooAsset.LocalPackageForPlay";
        private static string EditorLocalBundlesKey => $"GameNetty.YooAsset.UseLocalBundles:{Application.dataPath}";
        private static string EditorLastLocalPackageKey => $"GameNetty.YooAsset.LastLocalBuild:{Application.dataPath}";
        private static string editorLocalPackage;
        private static bool editorUsesLocalBundles;

        private static void ReadEditorPackageSelection()
        {
            string playOnce = SessionState.GetString(EditorLocalPackageKey, string.Empty);
            SessionState.EraseString(EditorLocalPackageKey);
            editorUsesLocalBundles = !string.IsNullOrEmpty(playOnce) || EditorLocalBundlesEnabled;
            editorLocalPackage = string.IsNullOrEmpty(playOnce) ? EditorLastLocalPackage : playOnce;
        }

        public static IEnumerable<string> EditorLocalRequiredLocations
        {
            get
            {
                yield return AdventureConfigRoot + AdventureConfigIndex.IndexFile;
                yield return AdventureConfigRoot + AdventureConfigIndex.GameplayFile;
                yield return AdventureConfigRoot + AdventureConfigIndex.ChallengesFile;
                yield return AdventureConfigRoot + OfflineStopsFile;
                yield return AdventureConfigRoot + EventModelsFile;
                yield return LandProfilesAddress;
                yield return JourneySceneAddress;
            }
        }

        public static bool EditorLocalBundlesEnabled
        {
            get => EditorPrefs.GetBool(EditorLocalBundlesKey, false);
            set => EditorPrefs.SetBool(EditorLocalBundlesKey, value);
        }

        public static string EditorLastLocalPackage
        {
            get => EditorPrefs.GetString(EditorLastLocalPackageKey, string.Empty);
            set => EditorPrefs.SetString(EditorLastLocalPackageKey, value);
        }

        public static BuildTarget EditorHostTarget => Application.platform switch
        {
            RuntimePlatform.WindowsEditor => BuildTarget.StandaloneWindows64,
            RuntimePlatform.OSXEditor => BuildTarget.StandaloneOSX,
            RuntimePlatform.LinuxEditor => BuildTarget.StandaloneLinux64,
            _ => BuildTarget.NoTarget
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static async void CheckLocalManifestOnPlay()
        {
            if (!editorUsesLocalBundles)
                return;

            try
            {
                await EnsureInitializedAsync();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
        }
#endif

        /// <summary>初始化资源包，查询版本后装载对应清单；编辑器使用本地包时还会检查必需地址。</summary>
        private static async Task InitializeAsync()
        {
            if (!YooAssets.Initialized)
                YooAssets.Initialize();
            package ??= YooAssets.TryGetPackage(PackageName) ?? YooAssets.CreatePackage(PackageName);

            if (package.InitializeStatus != EOperationStatus.Succeed)
                await CheckAsync(package.InitializeAsync(CreateParameters()));

            bool appendTimeTicks = StreamsAssets;
#if UNITY_EDITOR
            appendTimeTicks &= !editorUsesLocalBundles;
#endif
            var version = package.RequestPackageVersionAsync(appendTimeTicks);
            await CheckAsync(version);
            await CheckAsync(package.UpdatePackageManifestAsync(version.PackageVersion));
#if UNITY_EDITOR
            if (editorUsesLocalBundles)
            {
                string missing = EditorLocalRequiredLocations.FirstOrDefault(location => !package.CheckLocationValid(location));
                if (missing != null)
                    throw new InvalidDataException($"本地资源包 {version.PackageVersion} 缺少 {missing}。请运行 Build and Play Local Bundles 重建。");
                Debug.Log($"YooAsset 已加载本地资源包 {version.PackageVersion}。{editorLocalPackage}");
            }
#endif
        }

        /// <summary>根据构建平台、编辑器本地包选择及远端地址，确定 YooAsset 文件系统和后续加载模式。</summary>
        private static InitializeParameters CreateParameters()
        {
            deliveryMode = DeliveryMode.Local;
#if UNITY_EDITOR
            if (editorUsesLocalBundles)
            {
                if (!Directory.Exists(editorLocalPackage))
                    throw new InvalidOperationException("本地资源包目录不存在。请先使用 GameNetty → YooAsset → Build Local Bundles。");

#if UNITY_WEBGL
                // The Editor can be compiled with the Weixin or WebGL target selected.
                deliveryMode = DeliveryMode.Web;
                return new WebPlayModeParameters
                {
                    BundleLoadingMaxConcurrency = WebLoadConcurrency,
                    WebRemoteFileSystemParameters = FileSystemParameters.CreateDefaultWebRemoteFileSystemParameters(
                        new EditorBundleFiles(editorLocalPackage), disableUnityWebCache: true)
                };
#else
                var localFiles = FileSystemParameters.CreateDefaultBuildinFileSystemParameters(packageRoot: editorLocalPackage);
                localFiles.AddParameter(FileSystemParametersDefine.DISABLE_CATALOG_FILE, true);
                return new OfflinePlayModeParameters { BuildinFileSystemParameters = localFiles };
#endif
            }

            var simulation = EditorSimulateModeHelper.SimulateBuild(PackageName);
            return new EditorSimulateModeParameters
            {
                EditorFileSystemParameters = FileSystemParameters.CreateDefaultEditorFileSystemParameters(simulation.PackageRootDirectory)
            };
#else
            var file = Resources.Load<TextAsset>("GameAssetDelivery");
            var settings = file == null ? new DeliverySettings() : JsonUtility.FromJson<DeliverySettings>(file.text)
                ?? throw new InvalidOperationException("GameAssetDelivery.json 内容无效。");
            var remote = settings.CreateRemoteServices();
#if UNITY_WEBGL || TUANJIE_WEIXINMINIGAME || MINIGAME_SUBPLATFORM_WEIXIN
            var web = new WebPlayModeParameters { BundleLoadingMaxConcurrency = WebLoadConcurrency };
#if MINIGAME_SUBPLATFORM_WEIXIN || TUANJIE_WEIXINMINIGAME
            // Remote Weixin exports omit StreamingAssets and use the SDK file cache.
            if (remote != null)
            {
                deliveryMode = DeliveryMode.WeixinRemote;
                web.WebRemoteFileSystemParameters = GameNetty.Assets.WeixinBundleCache.CreateParameters(remote);
                return web;
            }
#else
            if (remote != null)
                web.WebRemoteFileSystemParameters = FileSystemParameters.CreateDefaultWebRemoteFileSystemParameters(remote);
#endif
            deliveryMode = DeliveryMode.Web;
            web.WebServerFileSystemParameters = FileSystemParameters.CreateDefaultWebServerFileSystemParameters();
            return web;
#else
            if (remote != null)
            {
                deliveryMode = DeliveryMode.Host;
                return new HostPlayModeParameters
                {
                    BuildinFileSystemParameters = FileSystemParameters.CreateDefaultBuildinFileSystemParameters(),
                    CacheFileSystemParameters = FileSystemParameters.CreateDefaultCacheFileSystemParameters(remote)
                };
            }

            return new OfflinePlayModeParameters
            {
                BuildinFileSystemParameters = FileSystemParameters.CreateDefaultBuildinFileSystemParameters()
            };
#endif
#endif
        }

#if UNITY_EDITOR && UNITY_WEBGL
        private sealed class EditorBundleFiles : IRemoteServices
        {
            private readonly Uri root;

            public EditorBundleFiles(string directory) =>
                root = new Uri(Path.GetFullPath(directory) + Path.DirectorySeparatorChar);

            public string GetRemoteMainURL(string fileName) => new Uri(root, Uri.EscapeDataString(fileName)).AbsoluteUri;
            public string GetRemoteFallbackURL(string fileName) => GetRemoteMainURL(fileName);
        }
#endif

        [Serializable]
        private sealed class DeliverySettings
        {
            public string cosRoot = "";
            public string weixinCosRoot = "";
            public string fallbackCosRoot = "";
            public string cdnRoot = "";
            public string fallbackCdnRoot = "";

            public IRemoteServices CreateRemoteServices()
            {
                string mainCosRoot = cosRoot;
#if MINIGAME_SUBPLATFORM_WEIXIN || TUANJIE_WEIXINMINIGAME
                if (!string.IsNullOrWhiteSpace(weixinCosRoot))
                    mainCosRoot = weixinCosRoot;
#endif
                if (!string.IsNullOrWhiteSpace(mainCosRoot))
                    return new RemoteServices(mainCosRoot, fallbackCosRoot, httpsOnly: true);
                if (!string.IsNullOrWhiteSpace(cdnRoot))
                    return new RemoteServices(cdnRoot, fallbackCdnRoot, httpsOnly: false);
                return null;
            }
        }

        private sealed class RemoteServices : IRemoteServices
        {
            private readonly string root;
            private readonly string fallback;

            public RemoteServices(string mainRoot, string fallbackRoot, bool httpsOnly)
            {
                root = ValidateRoot(mainRoot, httpsOnly);
                fallback = string.IsNullOrWhiteSpace(fallbackRoot) ? root : ValidateRoot(fallbackRoot, httpsOnly);
            }

            public string GetRemoteMainURL(string fileName) => root + "/" + fileName;
            public string GetRemoteFallbackURL(string fileName) => fallback + "/" + fileName;

            private static string ValidateRoot(string value, bool httpsOnly)
            {
                if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out Uri uri) ||
                    (uri.Scheme != Uri.UriSchemeHttps && (httpsOnly || uri.Scheme != Uri.UriSchemeHttp)) ||
                    string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo) ||
                    !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
                    throw new InvalidOperationException(httpsOnly ? "COS 资源目录必须是有效的 HTTPS 地址。" : "无效的资源服务器目录。");
                return uri.AbsoluteUri.TrimEnd('/');
            }
        }
    }
}
