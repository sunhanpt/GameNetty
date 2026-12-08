using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using YooAsset;
using Object = UnityEngine.Object;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace CapybaraRebuild
{
    public static class GameAssets
    {
        public const string PackageName = "GameNetty";
        internal const string AdventureConfigRoot = "Config/Adventure/";
        internal const string LandProfilesAddress = AdventureConfigRoot + "landprofiles";
        private const string JourneySceneAddress = "Scenes/Adventure";
        private const string OfflineStopsFile = "offlinestops";
        private const string EventModelsFile = "eventmodels";
        public enum UiGroup { Camp, CampDetails, CampGear, Talent, Journey, Skills, Wheel, Result, Developer }

        // The collector uses the same grouping so loading one prefab does not pull in art for another screen.
        public static UiGroup GetUiGroup(string address)
        {
            string name = address.Substring(address.LastIndexOf('/') + 1);
            if (name.StartsWith("Talent", StringComparison.Ordinal) || name is "CampTalent" or "InputShield")
                return UiGroup.Talent;
            if (name.StartsWith("Shop", StringComparison.Ordinal) ||
                name.StartsWith("Equipment", StringComparison.Ordinal) || name.StartsWith("ChestReward", StringComparison.Ordinal))
                return UiGroup.CampGear;
            if (name.StartsWith("Wheel", StringComparison.Ordinal) || name.StartsWith("Fortune", StringComparison.Ordinal))
                return UiGroup.Wheel;
            if (name.StartsWith("LearnedSkill", StringComparison.Ordinal) || name.StartsWith("Skill", StringComparison.Ordinal))
                return UiGroup.Skills;
            if (name.StartsWith("AdventureReward", StringComparison.Ordinal))
                return UiGroup.Result;
            return name switch
            {
                "Camp" or "CampMenu" or "PlayerHud" or "CampCurrencies" or "CampNavigation" or "CampShortcuts" or "CampTab" or
                "CampTabActive" or "CampUnlockNotice" or "World" or "WorldView" or "SeaRaft" or "Art" or "Rect" or
                "Panel" or "ListAction" or "ListLabel" or "ListRow" or "LoadError" or "SaveError" or "SaveRecovery" => UiGroup.Camp,
                "ChapterPicker" or "ChallengePicker" or "ChapterMilestones" or "ChapterSweep" or "ChapterStart" or
                "ChapterRewards" or "PlayerProfile" or "ChestInventory" => UiGroup.CampDetails,
                "CampDialogs" or "CampItems" or "CampPages" or "ChestRates" or "GearUtility" or
                "MountCatalog" or "MountCatalogRow" or "PurchasePreview" => UiGroup.CampGear,
                "AngelChoice" or "DemonChoice" or "ChestChoice" => UiGroup.Skills,
                "AdventureResult" or "AdventureVictoryAnimation" or "ChallengeResult" or "ResultReturn" or
                "DamageResultEntry" or "Victory" => UiGroup.Result,
                "GmPicker" => UiGroup.Developer,
                _ => UiGroup.Journey
            };
        }

        // Common UI and hero assets survive scene transitions. World-specific handles retire in camp.
        private static readonly Dictionary<(string, Type), AssetHandle> Assets = new();
        private const int WebLoadConcurrency = 6;
        private static Queue<TaskCompletionSource<bool>> waitingLoadSlots = new();
        private static int occupiedLoadSlots;
        private static int activePreloads;
        private static bool journeySceneClosed;
        internal static bool WorldLoadsPending => activePreloads != 0;
        private static ResourcePackage package;
        private static Task initialization;
        private static Task catalogPreparation;
        private static Task adventureConfigPreparation;
        private static Task challengeConfigPreparation;
        private static Task battlePreparation;
        private static bool downloadBeforeLoading;
        private static bool preloadBeforeLoading;
        private static HashSet<string> spriteAddresses;
        private static readonly Dictionary<(string, Type), Task> Preloads = new();
        private static readonly Dictionary<UiGroup, Task> UiPreparations = new();
        internal static bool StreamsAssets => preloadBeforeLoading || downloadBeforeLoading;
        internal static bool SupportsBackgroundDownloads => downloadBeforeLoading || weixinBundleCache;
        private static bool weixinBundleCache;
#if UNITY_EDITOR
        public const string EditorLocalPackageKey = "GameNetty.YooAsset.LocalPackageForPlay";
        private static string EditorLocalBundlesKey => $"GameNetty.YooAsset.UseLocalBundles:{Application.dataPath}";
        private static string EditorLastLocalPackageKey => $"GameNetty.YooAsset.LastLocalBuild:{Application.dataPath}";
        private static string editorLocalPackage;
        private static bool editorUsesLocalBundles;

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

#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            var previousSlots = waitingLoadSlots;
            waitingLoadSlots = new();
            occupiedLoadSlots = activePreloads = 0;
            while (previousSlots.Count != 0)
                previousSlots.Dequeue().TrySetCanceled();
            Assets.Clear();
            Preloads.Clear();
            UiPreparations.Clear();
            package = null;
            initialization = null;
            catalogPreparation = null;
            adventureConfigPreparation = null;
            challengeConfigPreparation = null;
            battlePreparation = null;
            downloadBeforeLoading = false;
            weixinBundleCache = false;
            preloadBeforeLoading = false;
            journeySceneClosed = false;
            spriteAddresses = null;
#if UNITY_EDITOR
            string playOnce = SessionState.GetString(EditorLocalPackageKey, string.Empty);
            SessionState.EraseString(EditorLocalPackageKey);
            editorUsesLocalBundles = !string.IsNullOrEmpty(playOnce) || EditorLocalBundlesEnabled;
            editorLocalPackage = string.IsNullOrEmpty(playOnce) ? EditorLastLocalPackage : playOnce;
#endif
        }

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static async void CheckLocalManifestOnPlay()
        {
            if (!editorUsesLocalBundles)
                return;

            try
            {
                await Retryable(ref initialization, InitializeAsync);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
        }
#endif

        public static Task PrepareCatalogAsync(Action<string> report = null) =>
            Retryable(ref catalogPreparation, () => PrepareConfigAsync(report, AdventureConfigIndex.IndexFile));

        internal static Task PrepareAdventureConfigAsync(Action<string> report = null) =>
            Retryable(ref adventureConfigPreparation, () => PrepareConfigAsync(report,
                AdventureConfigIndex.GameplayFile, OfflineStopsFile, EventModelsFile));

        internal static Task PrepareChallengeConfigAsync(Action<string> report = null) =>
            Retryable(ref challengeConfigPreparation, () => PrepareConfigAsync(report, AdventureConfigIndex.ChallengesFile));

        private static async Task PrepareConfigAsync(Action<string> report, params string[] names)
        {
            await Retryable(ref initialization, InitializeAsync);
            var locations = names.Select(name => AdventureConfigRoot + name).ToArray();
            foreach (string location in locations)
            {
                if (!package.CheckLocationValid(location))
                    throw new InvalidOperationException($"YooAsset 清单缺少配置资源 {location}，请检查当前平台的资源版本。");
            }

            if (preloadBeforeLoading || downloadBeforeLoading)
                await PrepareLocationsAsync(locations, report);
        }

        internal static Task PrepareUiAsync(UiGroup group, Action<string> report = null)
        {
            UiPreparations.TryGetValue(group, out Task task);
            UiPreparations[group] = Retryable(ref task, () => PrepareUiGroupAsync(group, report));
            return task;
        }

        private static async Task PrepareUiGroupAsync(UiGroup group, Action<string> report)
        {
            await Retryable(ref initialization, InitializeAsync);
            if (!preloadBeforeLoading && !downloadBeforeLoading)
                return;

            await PrepareAddressesAsync(UiLocations(group), report);
        }

        private static IEnumerable<string> UiLocations(UiGroup group)
        {
            var locations = package.GetAssetInfos("ui").Select(info => info.Address)
                .Where(address => address.StartsWith("UI/", StringComparison.Ordinal) && GetUiGroup(address) == group);

            IEnumerable<string> InDirectory(string tag, string directory) => package.GetAssetInfos(tag)
                .Select(info => info.Address).Where(address => address.StartsWith(directory, StringComparison.Ordinal));

            var additional = group switch
            {
                UiGroup.Camp => InDirectory("actor", "SpineActors/Hero/").Concat(InDirectory("ui", "Reference/CampMenu/"))
                    .Concat(new[] { "Reference/Magic", "Reference/Town-sky-1", LandProfilesAddress,
                        "Reference/Hero", "Art/Hero", "Art/Pet", "Art/SeaCurrent", "Art/SeaDusk", "Art/SeaNight" }),
                UiGroup.CampGear => InDirectory("ui", "Reference/CampPages/"),
                UiGroup.Talent => InDirectory("ui", "Reference/CampTalent/"),
                UiGroup.Journey => InDirectory("audio", "Audio/").Concat(new[] { "Art/Camp", "Art/Chest", "Art/Spark", "Reference/Pill" }),
                UiGroup.Skills => InDirectory("ui", "Reference/SkillUI/Chrome/"),
                UiGroup.Wheel => InDirectory("ui", "Reference/FortuneWheel/"),
                UiGroup.Result => InDirectory("ui", "Reference/AdventureVictory/")
                    .Concat(InDirectory("actor", "SpineActors/JourneyVictory/")).Append("Reference/SkillUI/Chrome/LearnedBook"),
                _ => Array.Empty<string>()
            };
            return locations.Concat(additional);
        }

        internal static ResourceDownloaderOperation CreateCampBackgroundDownload(bool highPriority, Adventure camp)
        {
            if (!highPriority)
                return package.CreateResourceDownloader(downloadingMaxNumber: 1, failedTryAgain: 2);

            var locations = WorldView.WorldAddresses(camp)
                .Concat(UiLocations(UiGroup.Journey))
                .Concat(UiLocations(UiGroup.Skills))
                .Concat(UiLocations(UiGroup.CampDetails))
                .Concat(UiLocations(UiGroup.CampGear))
                .Distinct(StringComparer.Ordinal).Where(package.CheckLocationValid).ToArray();
            return package.CreateBundleDownloader(locations, recursiveDownload: false, downloadingMaxNumber: 2, failedTryAgain: 2);
        }

        internal static Task PrepareBattleAsync(Action<string> report = null) =>
            Retryable(ref battlePreparation, () => PrepareBattleAssetsAsync(report));

        private static async Task PrepareBattleAssetsAsync(Action<string> report)
        {
            await Retryable(ref initialization, InitializeAsync);
            if (!preloadBeforeLoading && !downloadBeforeLoading)
                return;

            await PrepareAddressesAsync(package.GetAssetInfos(new[] { "actor", "effect" })
                .Select(info => info.Address).Where(address => address.StartsWith("Reference/CombatEffects/", StringComparison.Ordinal) ||
                    address.StartsWith("SpineActors/Fight/", StringComparison.Ordinal))
                .Concat(new[] { "Art/Boss", "Art/Slime", "Art/Wolf", "Art/KnifePortal", "Reference/Mage", "Reference/MageProjectile" }), report);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal static Task PrepareGmAssetsAsync() =>
            PrepareAsync(new[] { "map", "enemy", "ui", "art", "actor", "effect", "audio" }, null);
#endif

        public static async Task PrepareAddressesAsync(IEnumerable<string> addresses, Action<string> report = null)
        {
            await Retryable(ref initialization, InitializeAsync);
            if (!preloadBeforeLoading && !downloadBeforeLoading)
                return;

            string[] locations = addresses.Distinct(StringComparer.Ordinal).Where(package.CheckLocationValid).ToArray();
            await PrepareLocationsAsync(locations, report);
        }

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
            journeySceneClosed = false;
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

        private static async Task PrepareAsync(string[] tags, Action<string> report)
        {
            if (initialization?.Status != TaskStatus.RanToCompletion)
                report?.Invoke("正在检查资源版本…");
            await Retryable(ref initialization, InitializeAsync);
            if (!preloadBeforeLoading && !downloadBeforeLoading)
                return;

            string[] locations = package.GetAssetInfos(tags).Select(info => info.Address).ToArray();
            await PrepareLocationsAsync(locations, report);
        }

        private static async Task PrepareLocationsAsync(string[] locations, Action<string> report)
        {
            if (locations.Length == 0)
                return;

            if (preloadBeforeLoading)
            {
                await PreloadAsync(locations, report);
                return;
            }

            var downloader = package.CreateBundleDownloader(locations, recursiveDownload: true, 6, 2);
            if (downloader.TotalDownloadCount == 0)
                return;
            downloader.DownloadUpdateCallback = data => report?.Invoke($"正在下载资源… {data.Progress:P0}");
            downloader.BeginDownload();
            await CheckAsync(downloader);
        }

        private static async Task InitializeAsync()
        {
            if (!YooAssets.Initialized)
                YooAssets.Initialize();
            package ??= YooAssets.TryGetPackage(PackageName) ?? YooAssets.CreatePackage(PackageName);

            if (package.InitializeStatus != EOperationStatus.Succeed)
                await CheckAsync(package.InitializeAsync(CreateParameters()));

            bool appendTimeTicks = downloadBeforeLoading || preloadBeforeLoading;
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

        private static InitializeParameters CreateParameters()
        {
#if UNITY_EDITOR
            if (editorUsesLocalBundles)
            {
                if (!Directory.Exists(editorLocalPackage))
                    throw new InvalidOperationException("本地资源包目录不存在。请先使用 GameNetty → YooAsset → Build Local Bundles。");

#if UNITY_WEBGL
                // The Editor can be compiled with the Weixin or WebGL target selected.
                preloadBeforeLoading = true;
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
            preloadBeforeLoading = true;
#if MINIGAME_SUBPLATFORM_WEIXIN || TUANJIE_WEIXINMINIGAME
            weixinBundleCache = remote != null;
#endif
            return new WebPlayModeParameters
            {
                BundleLoadingMaxConcurrency = WebLoadConcurrency,
#if MINIGAME_SUBPLATFORM_WEIXIN || TUANJIE_WEIXINMINIGAME
                // The Weixin export serves YooAsset bundles from COS and omits StreamingAssets.
                WebServerFileSystemParameters = remote == null ?
                    FileSystemParameters.CreateDefaultWebServerFileSystemParameters() : null,
#else
                WebServerFileSystemParameters = FileSystemParameters.CreateDefaultWebServerFileSystemParameters(),
#endif
                WebRemoteFileSystemParameters = remote == null ? null :
#if MINIGAME_SUBPLATFORM_WEIXIN || TUANJIE_WEIXINMINIGAME
                    GameNetty.Assets.WeixinBundleCache.CreateParameters(remote)
#else
                    FileSystemParameters.CreateDefaultWebRemoteFileSystemParameters(remote)
#endif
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

        private static async Task PreloadAsync(string[] locations, Action<string> report)
        {
            spriteAddresses ??= new HashSet<string>(package.GetAssetInfos("sprite").Select(info => info.Address), StringComparer.Ordinal);
            Type AssetType(string address) => spriteAddresses.Contains(address) ? typeof(Sprite) : typeof(Object);

            string[] missing = locations.Where(address => !Assets.ContainsKey((address, AssetType(address)))).ToArray();
            if (missing.Length == 0) return;
            int next = 0, completed = 0;
            bool failed = false;
            var session = waitingLoadSlots;
            activePreloads++;
            try
            {
                report?.Invoke("正在准备游戏资源… 0%");
                var workers = new Task[Math.Min(WebLoadConcurrency, missing.Length)];
                for (int i = 0; i < workers.Length; i++)
                    workers[i] = LoadNextAsync();
                await Task.WhenAll(workers);
            }
            finally
            {
                if (session == waitingLoadSlots && --activePreloads == 0 && journeySceneClosed)
                    ReleaseWorldAssetsExcept(null);
            }

            async Task LoadNextAsync()
            {
                // Continuations run on Unity's main thread. A free slot immediately takes the next address.
                while (!failed && next < missing.Length)
                {
                    if (session != waitingLoadSlots) throw new OperationCanceledException();
                    string address = missing[next++];
                    try
                    {
                        await PreloadAssetAsync(address, AssetType(address));
                        completed++;
                        if (report != null)
                            report($"正在准备游戏资源… {completed * 100 / missing.Length}%");
                    }
                    catch
                    {
                        failed = true;
                        throw;
                    }
                }
            }
        }

        private static async Task PreloadAssetAsync(string address, Type type)
        {
            var key = (address, type);
            if (Assets.ContainsKey(key))
                return;
            if (!Preloads.TryGetValue(key, out Task load))
                Preloads.Add(key, load = LoadAndKeepAsync(address, type));
            try
            {
                await load;
            }
            finally
            {
                if (Preloads.TryGetValue(key, out var current) && current == load)
                    Preloads.Remove(key);
            }
        }

        private static async Task LoadAndKeepAsync(string address, Type type)
        {
            var slots = waitingLoadSlots;
            if (occupiedLoadSlots == WebLoadConcurrency)
            {
                // Hand off on the Unity thread, including single-threaded Weixin players.
                var slot = new TaskCompletionSource<bool>();
                slots.Enqueue(slot);
                await slot.Task;
            }
            else occupiedLoadSlots++;
            try
            {
                AssetHandle handle = type == typeof(Object) ? package.LoadAssetAsync(address) : package.LoadAssetAsync(address, type);
                await handle.Task;
                if (slots != waitingLoadSlots)
                {
                    if (handle.IsValid) handle.Release();
                    throw new OperationCanceledException();
                }
                if (handle.Status == EOperationStatus.Succeed)
                {
                    Assets.Add((address, type), handle);
                    return;
                }
                string error = handle.LastError;
                handle.Release();
                throw new InvalidOperationException($"无法预加载 {address}。{error}");
            }
            finally
            {
                if (slots.Count > 0)
                    slots.Dequeue().SetResult(true);
                else if (slots == waitingLoadSlots)
                    occupiedLoadSlots--;
            }
        }

        private static async Task CheckAsync(AsyncOperationBase operation)
        {
            await operation.Task;
            if (operation.Status != EOperationStatus.Succeed)
                throw new InvalidOperationException(operation.Error);
        }

        internal static bool IsWorldAsset(string address) =>
            address.StartsWith("Map/", StringComparison.Ordinal) ||
            address.StartsWith("EnemyRigs/", StringComparison.Ordinal) ||
            address.StartsWith("SpineActors/Fight/", StringComparison.Ordinal) ||
            address.StartsWith("Reference/CombatEffects/", StringComparison.Ordinal);

        internal static void ReleaseWorldAssetsExcept(HashSet<string> keep)
        {
            var retired = Assets.Keys.Where(key => IsWorldAsset(key.Item1) && keep?.Contains(key.Item1) != true).ToArray();
            foreach (var key in retired)
            {
                Assets[key].Release();
                Assets.Remove(key);
                SpinePoseSource.ForgetSkeleton(key.Item1);
            }
            battlePreparation = null;
            if (retired.Length != 0)
                package.UnloadUnusedAssetsAsync();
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

        public sealed class JourneyScene
        {
            private readonly SceneHandle handle;

            internal JourneyScene(SceneHandle handle) => this.handle = handle;

            public Scene Scene => handle.SceneObject;

            public async Task UnloadAsync()
            {
                await CheckAsync(handle.UnloadAsync());
                journeySceneClosed = true;
                if (!WorldLoadsPending)
                    ReleaseWorldAssetsExcept(null);
            }
        }
    }
}
