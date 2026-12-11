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
        /// <summary>表示当前运行环境采用的资源准备与加载方式。</summary>
        private enum DeliveryMode { Local, Host, Web, WeixinRemote }
        /// <summary>本次初始化选定的资源交付模式。</summary>
        private static DeliveryMode deliveryMode;
        /// <summary>当前模式是否需要通过分发流程准备资源。</summary>
        internal static bool StreamsAssets => deliveryMode != DeliveryMode.Local;
        /// <summary>当前模式是否预先保留异步加载句柄供界面同步读取。</summary>
        private static bool UsesAsyncAssetHandles => deliveryMode is DeliveryMode.Web or DeliveryMode.WeixinRemote;
        /// <summary>当前模式是否可在进入营地后启动后台下载。</summary>
        internal static bool SupportsBackgroundDownloads => deliveryMode is DeliveryMode.Host or DeliveryMode.WeixinRemote;

        /// <summary>复用正在进行的初始化，等待资源包可以接收请求。</summary>
        private static Task EnsureInitializedAsync() => Retryable(ref initialization, InitializeAsync);

#if UNITY_EDITOR
        /// <summary>编辑器本地包路径的偏好键。</summary>
        public const string EditorLocalPackageKey = "GameNetty.YooAsset.LocalPackageForPlay";
        /// <summary>编辑器本地资源包测试开关的偏好键。</summary>
        private static string EditorLocalBundlesKey => $"GameNetty.YooAsset.UseLocalBundles:{Application.dataPath}";
        /// <summary>编辑器上次验证过的资源包路径偏好键。</summary>
        private static string EditorLastLocalPackageKey => $"GameNetty.YooAsset.LastLocalBuild:{Application.dataPath}";
        /// <summary>本次编辑器运行使用的本地包位置。</summary>
        private static string editorLocalPackage;
        /// <summary>本次编辑器运行是否读取已构建的资源。</summary>
        private static bool editorUsesLocalBundles;

        /// <summary>读取编辑器保存的本地资源包选择。</summary>
        private static void ReadEditorPackageSelection()
        {
            string playOnce = SessionState.GetString(EditorLocalPackageKey, string.Empty);
            SessionState.EraseString(EditorLocalPackageKey);
            editorUsesLocalBundles = !string.IsNullOrEmpty(playOnce) || EditorLocalBundlesEnabled;
            editorLocalPackage = string.IsNullOrEmpty(playOnce) ? EditorLastLocalPackage : playOnce;
        }

        /// <summary>本地包在运行测试前必须能解析的地址。</summary>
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

        /// <summary>编辑器是否已启用本地资源包测试。</summary>
        public static bool EditorLocalBundlesEnabled
        {
            get => EditorPrefs.GetBool(EditorLocalBundlesKey, false);
            set => EditorPrefs.SetBool(EditorLocalBundlesKey, value);
        }

        /// <summary>上次选择用于本地验证的资源包。</summary>
        public static string EditorLastLocalPackage
        {
            get => EditorPrefs.GetString(EditorLastLocalPackageKey, string.Empty);
            set => EditorPrefs.SetString(EditorLastLocalPackageKey, value);
        }

        /// <summary>编辑器本地验证对应的构建目标。</summary>
        public static BuildTarget EditorHostTarget => Application.platform switch
        {
            RuntimePlatform.WindowsEditor => BuildTarget.StandaloneWindows64,
            RuntimePlatform.OSXEditor => BuildTarget.StandaloneOSX,
            RuntimePlatform.LinuxEditor => BuildTarget.StandaloneLinux64,
            _ => BuildTarget.NoTarget
        };

        /// <summary>进入运行模式前检查本地清单与必要资源。</summary>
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
        /// <summary>将本地构建文件的位置转换为编辑器资源请求地址。</summary>
        private sealed class EditorBundleFiles : IRemoteServices
        {
            /// <summary>构造主下载 URL 使用的根地址。</summary>
            private readonly Uri root;

            /// <summary>将本地构建目录转换为读取 Bundle 使用的文件 URI。</summary>
            /// <param name="directory">包含本地清单和 Bundle 的构建输出目录。</param>
            public EditorBundleFiles(string directory) =>
                root = new Uri(Path.GetFullPath(directory) + Path.DirectorySeparatorChar);

            /// <summary>根据文件名生成主站下载地址。</summary>
            /// <param name="fileName">清单提供的文件名。</param>
            public string GetRemoteMainURL(string fileName) => new Uri(root, Uri.EscapeDataString(fileName)).AbsoluteUri;
            /// <summary>根据文件名生成备用下载地址。</summary>
            /// <param name="fileName">清单提供的文件名。</param>
            public string GetRemoteFallbackURL(string fileName) => GetRemoteMainURL(fileName);
        }
#endif

        /// <summary>按平台配置资源主站与备用站点。</summary>
        [Serializable]
        private sealed class DeliverySettings
        {
            /// <summary>常规平台的 COS 资源根地址。</summary>
            public string cosRoot = "";
            /// <summary>微信小游戏平台的 COS 资源根地址。</summary>
            public string weixinCosRoot = "";
            /// <summary>微信小游戏的 HTTPS CDN 下载目录，留空时沿用 COS；发布工具始终使用 COS 地址。</summary>
            public string weixinCdnRoot = "";
            /// <summary>COS 备用资源根地址。</summary>
            public string fallbackCosRoot = "";
            /// <summary>CDN 主资源根地址。</summary>
            public string cdnRoot = "";
            /// <summary>CDN 备用资源根地址。</summary>
            public string fallbackCdnRoot = "";

            /// <summary>为当前平台构造主备资源地址解析器。</summary>
            public IRemoteServices CreateRemoteServices()
            {
                string mainCosRoot = cosRoot;
#if MINIGAME_SUBPLATFORM_WEIXIN || TUANJIE_WEIXINMINIGAME
                if (!string.IsNullOrWhiteSpace(weixinCosRoot))
                    mainCosRoot = weixinCosRoot;
                if (!string.IsNullOrWhiteSpace(weixinCdnRoot))
                    return new RemoteServices(weixinCdnRoot, mainCosRoot, httpsOnly: true);
#endif
                if (!string.IsNullOrWhiteSpace(mainCosRoot))
                    return new RemoteServices(mainCosRoot, fallbackCosRoot, httpsOnly: true);
                if (!string.IsNullOrWhiteSpace(cdnRoot))
                    return new RemoteServices(cdnRoot, fallbackCdnRoot, httpsOnly: false);
                return null;
            }
        }

        /// <summary>将清单文件名解析为当前平台的主备下载地址。</summary>
        private sealed class RemoteServices : IRemoteServices
        {
            /// <summary>构造主下载 URL 使用的根地址。</summary>
            private readonly string root;
            /// <summary>构造备用下载 URL 使用的根地址。</summary>
            private readonly string fallback;

            /// <summary>保存下载请求使用的主地址与备用地址。</summary>
            /// <param name="mainRoot">主下载根地址。</param>
            /// <param name="fallbackRoot">备用下载根地址；未指定时沿用主地址。</param>
            /// <param name="httpsOnly">是否要求资源根地址使用 HTTPS。</param>
            public RemoteServices(string mainRoot, string fallbackRoot, bool httpsOnly)
            {
                root = ValidateRoot(mainRoot, httpsOnly);
                fallback = string.IsNullOrWhiteSpace(fallbackRoot) ? root : ValidateRoot(fallbackRoot, httpsOnly);
            }

            /// <summary>根据文件名生成主站下载地址。</summary>
            /// <param name="fileName">清单提供的文件名。</param>
            public string GetRemoteMainURL(string fileName) => root + "/" + fileName;
            /// <summary>根据文件名生成备用下载地址。</summary>
            /// <param name="fileName">清单提供的文件名。</param>
            public string GetRemoteFallbackURL(string fileName) => fallback + "/" + fileName;

            /// <summary>校验并规范化资源服务根地址。</summary>
            /// <param name="value">当前操作需要读取或应用的值。</param>
            /// <param name="httpsOnly">是否要求资源根地址使用 HTTPS。</param>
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
