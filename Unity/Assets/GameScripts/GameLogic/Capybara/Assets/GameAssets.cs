using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using YooAsset;
using Object = UnityEngine.Object;

namespace CapybaraRebuild
{
    public static class GameAssets
    {
        public const string PackageName = "GameNetty";
        private const string JourneySceneAddress = "Scenes/Adventure";
        private static readonly string[] JourneyTags = { "journey", "scene" };
        private static readonly string[] DemoTags = { "demo" };

        // Renderers retain textures and prefabs across scene transitions. Keep their handles for the player lifetime.
        private static readonly Dictionary<(string, Type), AssetHandle> Assets = new();
        private static ResourcePackage package;
        private static Task initialization;
        private static Task journeyPreparation;
        private static Task demoPreparation;
        private static bool downloadBeforeLoading;
        private static bool preloadBeforeLoading;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            Assets.Clear();
            package = null;
            initialization = null;
            journeyPreparation = null;
            demoPreparation = null;
            downloadBeforeLoading = false;
            preloadBeforeLoading = false;
        }

        public static Task PrepareJourneyAsync(Action<string> report = null) =>
            Retryable(ref journeyPreparation, () => PrepareAsync(JourneyTags, "journey", report));

        public static Task PrepareDemoAsync(Action<string> report = null) =>
            Retryable(ref demoPreparation, () => PrepareAsync(DemoTags, "demo", report));

        public static T Load<T>(string address) where T : Object
        {
            if (package == null)
                throw new InvalidOperationException("游戏资源包尚未初始化。");
            if (Assets.TryGetValue((address, typeof(T)), out AssetHandle cached))
                return cached.AssetObject as T;

            if (!package.CheckLocationValid(address))
                return null;
            if (preloadBeforeLoading)
            {
                if (typeof(T) == typeof(Texture2D) && Assets.TryGetValue((address, typeof(Sprite)), out cached))
                    return (cached.AssetObject as Sprite)?.texture as T;
                if (Assets.TryGetValue((address, typeof(Object)), out cached))
                    return cached.AssetObject as T;
                throw new InvalidOperationException($"尚未预加载资源 {address}。");
            }

            AssetHandle handle = package.LoadAssetSync<T>(address);
            if (handle.Status == EOperationStatus.Succeed)
            {
                Assets.Add((address, typeof(T)), handle);
                return handle.AssetObject as T;
            }

            string error = handle.LastError;
            handle.Release();
            Debug.LogWarning($"YooAsset 加载 {address} 失败。{error}");
            return null;
        }

        public static async Task<JourneyScene> LoadJourneySceneAsync()
        {
            SceneHandle handle = package.LoadSceneAsync(JourneySceneAddress, LoadSceneMode.Additive);
            await handle.Task;
            if (handle.Status == EOperationStatus.Succeed)
                return new JourneyScene(handle);

            string error = handle.LastError;
            handle.Release();
            throw new InvalidOperationException($"无法加载旅程场景。{error}");
        }

        private static Task Retryable(ref Task task, Func<Task> start)
        {
            if (task == null || task.IsFaulted || task.IsCanceled)
                task = start();
            return task;
        }

        private static async Task PrepareAsync(string[] tags, string preloadTag, Action<string> report)
        {
            report?.Invoke("正在检查资源版本…");
            await Retryable(ref initialization, InitializeAsync);

            if (downloadBeforeLoading)
            {
                var downloader = package.CreateResourceDownloader(tags, 6, 2);
                if (downloader.TotalDownloadCount > 0)
                {
                    downloader.DownloadUpdateCallback = data =>
                        report?.Invoke($"正在下载资源… {data.Progress:P0}");
                    downloader.BeginDownload();
                    await CheckAsync(downloader);
                }
            }

            if (preloadBeforeLoading)
                await PreloadAsync(preloadTag, report);
        }

        private static async Task InitializeAsync()
        {
            if (!YooAssets.Initialized)
                YooAssets.Initialize();
            package ??= YooAssets.TryGetPackage(PackageName) ?? YooAssets.CreatePackage(PackageName);

            if (package.InitializeStatus != EOperationStatus.Succeed)
                await CheckAsync(package.InitializeAsync(CreateParameters()));

            var version = package.RequestPackageVersionAsync(appendTimeTicks: downloadBeforeLoading || preloadBeforeLoading);
            await CheckAsync(version);
            await CheckAsync(package.UpdatePackageManifestAsync(version.PackageVersion));
        }

        private static InitializeParameters CreateParameters()
        {
#if UNITY_EDITOR
            var simulation = EditorSimulateModeHelper.SimulateBuild(PackageName);
            return new EditorSimulateModeParameters
            {
                EditorFileSystemParameters = FileSystemParameters.CreateDefaultEditorFileSystemParameters(simulation.PackageRootDirectory)
            };
#else
            var file = Resources.Load<TextAsset>("GameAssetDelivery");
            var settings = file == null ? new DeliverySettings() : JsonUtility.FromJson<DeliverySettings>(file.text)
                ?? throw new InvalidOperationException("GameAssetDelivery.json 内容无效。");
            var remote = string.IsNullOrWhiteSpace(settings.cdnRoot) ? null : new RemoteServices(settings);
#if UNITY_WEBGL || TUANJIE_WEIXINMINIGAME
            preloadBeforeLoading = true;
            return new WebPlayModeParameters
            {
                BundleLoadingMaxConcurrency = 6,
                WebServerFileSystemParameters = FileSystemParameters.CreateDefaultWebServerFileSystemParameters(),
                WebRemoteFileSystemParameters = remote == null ? null :
                    FileSystemParameters.CreateDefaultWebRemoteFileSystemParameters(remote)
            };
#else
            if (remote != null)
            {
                downloadBeforeLoading = true;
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

        private static async Task PreloadAsync(string tag, Action<string> report)
        {
            // WebGL bundle fetches are asynchronous. Prepare the selected entry point before synchronous UI code runs.
            var sprites = new HashSet<string>(StringComparer.Ordinal);
            foreach (AssetInfo info in package.GetAssetInfos("sprite"))
                sprites.Add(info.Address);

            AssetInfo[] assets = package.GetAssetInfos(tag);
            const int batchSize = 8;
            for (int start = 0; start < assets.Length; start += batchSize)
            {
                report?.Invoke($"正在准备游戏资源… {start * 100 / assets.Length}%");
                var work = new Task[Math.Min(batchSize, assets.Length - start)];
                for (int i = 0; i < work.Length; i++)
                {
                    string address = assets[start + i].Address;
                    work[i] = PreloadAssetAsync(address, sprites.Contains(address) ? typeof(Sprite) : typeof(Object));
                }
                await Task.WhenAll(work);
            }
        }

        private static async Task PreloadAssetAsync(string address, Type type)
        {
            var key = (address, type);
            if (Assets.ContainsKey(key))
                return;

            AssetHandle handle = type == typeof(Object) ? package.LoadAssetAsync(address) : package.LoadAssetAsync(address, type);
            await handle.Task;
            if (handle.Status == EOperationStatus.Succeed)
            {
                Assets.Add(key, handle);
                return;
            }

            string error = handle.LastError;
            handle.Release();
            throw new InvalidOperationException($"无法预加载 {address}。{error}");
        }

        private static async Task CheckAsync(AsyncOperationBase operation)
        {
            await operation.Task;
            if (operation.Status != EOperationStatus.Succeed)
                throw new InvalidOperationException(operation.Error);
        }

        [Serializable]
        private sealed class DeliverySettings
        {
            public string cdnRoot = "";
            public string fallbackCdnRoot = "";
        }

        private sealed class RemoteServices : IRemoteServices
        {
            private readonly string root;
            private readonly string fallback;

            public RemoteServices(DeliverySettings settings)
            {
                root = ValidateRoot(settings.cdnRoot);
                fallback = string.IsNullOrWhiteSpace(settings.fallbackCdnRoot) ? root : ValidateRoot(settings.fallbackCdnRoot);
            }

            public string GetRemoteMainURL(string fileName) => root + "/" + fileName;
            public string GetRemoteFallbackURL(string fileName) => fallback + "/" + fileName;

            private static string ValidateRoot(string value)
            {
                if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out Uri uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                    !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
                    throw new InvalidOperationException($"无效的资源服务器目录 {value}。");
                return uri.AbsoluteUri.TrimEnd('/');
            }
        }

        public sealed class JourneyScene
        {
            private readonly SceneHandle handle;

            internal JourneyScene(SceneHandle handle) => this.handle = handle;

            public Scene Scene => handle.SceneObject;

            public Task UnloadAsync() => CheckAsync(handle.UnloadAsync());
        }
    }
}
