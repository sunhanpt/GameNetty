using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using YooAsset;
using Object = UnityEngine.Object;

namespace CapybaraRebuild
{
    /// <summary>冒险客户端的 YooAsset 入口。按功能准备资源，并保管同步取图、实例化 Prefab 时需要的资源句柄。</summary>
    public static partial class GameAssets
    {
        /// <summary>YooAsset 中承载游戏资源清单的包名。</summary>
        public const string PackageName = "GameNetty";
        /// <summary>冒险配置在资源清单中的地址前缀。</summary>
        internal const string AdventureConfigRoot = "Config/Adventure/";
        /// <summary>陆地景物配置的资源地址。</summary>
        internal const string LandProfilesAddress = AdventureConfigRoot + "landprofiles";
        /// <summary>旅程场景的资源地址。</summary>
        private const string JourneySceneAddress = "Scenes/Adventure";
        /// <summary>离线旅程停靠点配置的资源名。</summary>
        private const string OfflineStopsFile = "offlinestops";
        /// <summary>事件到场景模型映射的配置名。</summary>
        private const string EventModelsFile = "eventmodels";

        // Common UI and hero assets survive scene transitions. World-specific handles retire in camp.
        /// <summary>已加载且仍持有的句柄，键由清单地址和请求类型共同组成。</summary>
        private static readonly Dictionary<(string, Type), AssetHandle> Assets = new();
        /// <summary>Web 异步资源加载同时占用的最大槽位数。</summary>
        private const int WebLoadConcurrency = 6;
        /// <summary>等待空闲加载槽的队列；队列实例也用于识别重置前的旧会话。</summary>
        private static Queue<TaskCompletionSource<bool>> waitingLoadSlots = new();
        /// <summary>当前会话已经占用的异步加载槽数量。</summary>
        private static int occupiedLoadSlots;
        /// <summary>尚未结束的预加载批次数，用来推迟场景资源释放。</summary>
        private static int activePreloads;
        /// <summary>旅程场景已关闭时，最后结束的预加载批次负责清理场景资源。</summary>
        private static bool journeySceneClosed;
        /// <summary>是否还有未完成的世界资源预加载批次。</summary>
        internal static bool WorldLoadsPending => activePreloads != 0;
        /// <summary>当前会话使用的 YooAsset 资源包实例。</summary>
        private static ResourcePackage package;
        /// <summary>各调用方共同等待的资源包初始化任务。</summary>
        private static Task initialization;
        /// <summary>首次准备配置目录的共享任务。</summary>
        private static Task catalogPreparation;
        /// <summary>常规冒险配置的共享准备任务。</summary>
        private static Task adventureConfigPreparation;
        /// <summary>挑战配置的共享准备任务。</summary>
        private static Task challengeConfigPreparation;
        /// <summary>战斗表现资源的共享准备任务。</summary>
        private static Task battlePreparation;
        /// <summary>当前清单带 sprite 标签的地址集合，用于选择与同步取图相同的请求类型。</summary>
        private static HashSet<string> spriteAddresses;
        /// <summary>正在执行的单资源加载；同一地址和类型的并发请求等待同一个任务。</summary>
        private static readonly Dictionary<(string, Type), Task> Preloads = new();
        /// <summary>各界面资源组当前使用的准备任务。</summary>
        private static readonly Dictionary<UiGroup, Task> UiPreparations = new();

        /// <summary>开始新的运行会话时取消旧队列中的等待者，清空上一轮的任务、句柄索引和平台选择。</summary>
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
            deliveryMode = DeliveryMode.Local;
            journeySceneClosed = false;
            spriteAddresses = null;
#if UNITY_EDITOR
            ReadEditorPackageSelection();
#endif
        }

        /// <summary>按当前清单过滤和去重地址；使用远程资源时，等待这批地址完成准备。</summary>
        /// <param name="addresses">本批需要准备的清单地址集合。</param>
        /// <param name="report">可选的进度回调，接收供界面展示的状态文字。</param>
        public static async Task PrepareAddressesAsync(IEnumerable<string> addresses, Action<string> report = null)
        {
            await EnsureInitializedAsync();
            if (!StreamsAssets)
                return;

            string[] locations = addresses.Distinct(StringComparer.Ordinal).Where(package.CheckLocationValid).ToArray();
            await PrepareLocationsAsync(locations, report);
        }

        /// <summary>按地址和类型同步取资源。Web 端要求调用方先预加载；清单中没有该地址时返回 null。</summary>
        /// <param name="address">YooAsset 清单中的逻辑资源地址。</param>
        public static T Load<T>(string address) where T : Object
        {
            if (package == null)
                throw new InvalidOperationException("游戏资源包尚未初始化。");
            if (Assets.TryGetValue((address, typeof(T)), out AssetHandle cached))
                return cached.AssetObject as T;

            if (!package.CheckLocationValid(address))
                return null;
            if (UsesAsyncAssetHandles)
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

        /// <summary>叠加加载冒险场景。成功后把场景句柄交给调用方，由其在退出冒险时卸载。</summary>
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

        /// <summary>并发调用共享同一项准备工作；上次失败或取消时，由下一次调用重新发起。</summary>
        /// <param name="task">按引用保存同一资源组的共享任务。</param>
        /// <param name="start">尚无可复用任务或之前失败时，用来创建新任务的委托。</param>
        private static Task Retryable(ref Task task, Func<Task> start)
        {
            if (task == null || task.IsFaulted || task.IsCanceled)
                task = start();
            return task;
        }

        /// <summary>按当前分发模式准备一组资源及其依赖。</summary>
        /// <param name="locations">本次准备的 YooAsset 资源地址集合。</param>
        /// <param name="report">可选的进度回调，接收供界面展示的状态文字。</param>
        private static Task PrepareLocationsAsync(string[] locations, Action<string> report)
        {
            if (locations.Length == 0)
                return Task.CompletedTask;
            // Web loads fetch missing bundles and retain asset handles for synchronous UI lookups.
            return deliveryMode switch
            {
                DeliveryMode.Web or DeliveryMode.WeixinRemote => PreloadAsync(locations, report),
                DeliveryMode.Host => DownloadBundlesAsync(locations, report),
                _ => Task.CompletedTask
            };
        }

        /// <summary>下载资源及递归依赖中尚未就绪的 Bundle。</summary>
        /// <param name="locations">本次准备的 YooAsset 资源地址集合。</param>
        /// <param name="report">可选的进度回调，接收供界面展示的状态文字。</param>
        private static async Task DownloadBundlesAsync(string[] locations, Action<string> report)
        {
            var downloader = package.CreateBundleDownloader(locations, recursiveDownload: true, 6, 2);
            if (downloader.TotalDownloadCount == 0)
                return;
            downloader.DownloadUpdateCallback = data => report?.Invoke($"正在下载资源… {data.Progress:P0}");
            downloader.BeginDownload();
            await CheckAsync(downloader);
        }

        /// <summary>让有限数量的加载任务轮流领取剩余地址。进度按已准备的资源数计算。</summary>
        /// <param name="locations">本次准备的 YooAsset 资源地址集合。</param>
        /// <param name="report">可选的进度回调，接收供界面展示的状态文字。</param>
        private static async Task PreloadAsync(string[] locations, Action<string> report)
        {
            // 同一贴图可能按 Sprite 或普通对象加载。清单标签决定预加载类型，缓存键也必须使用相同类型。
            spriteAddresses ??= new HashSet<string>(package.GetAssetInfos("sprite").Select(info => info.Address), StringComparer.Ordinal);
            // 根据资源地址选择与后续同步查询一致的加载类型。
            // address 为当前清单中的逻辑地址；sprite 标签决定是否按 Sprite 加载。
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
                // 队列实例也是会话标记。旧任务结束时只能清理自己的会话，不能扣减新会话的计数。
                if (session == waitingLoadSlots && --activePreloads == 0 && journeySceneClosed)
                    ReleaseWorldAssetsExcept(null);
            }

            // 从共享游标领取下一项，直到本批资源就绪或发生错误。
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

        /// <summary>同一地址和类型只发起一次加载，后来的调用等待同一个任务。</summary>
        /// <param name="address">YooAsset 清单中的逻辑资源地址。</param>
        /// <param name="type">资产类型，与地址一起构成句柄缓存和在途任务的键。</param>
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
                // 多个等待者都可能执行清理。核对任务身份可避免把同一键上新发起的重试移除。
                if (Preloads.TryGetValue(key, out var current) && current == load)
                    Preloads.Remove(key);
            }
        }

        /// <summary>在所有预加载批次之间共享并发名额，成功后保留句柄供同步读取。</summary>
        /// <param name="address">YooAsset 清单中的逻辑资源地址。</param>
        /// <param name="type">加载后供同步查找使用的 Unity 资产类型。</param>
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
                // 队首等待者直接继承当前名额；没有等待者时才归还计数。
                if (slots.Count > 0)
                    slots.Dequeue().SetResult(true);
                else if (slots == waitingLoadSlots)
                    occupiedLoadSlots--;
            }
        }

        /// <summary>等待 YooAsset 操作结束，并把失败状态转成异常。</summary>
        /// <param name="operation">需要跟踪或等待的异步操作。</param>
        private static async Task CheckAsync(AsyncOperationBase operation)
        {
            await operation.Task;
            if (operation.Status != EOperationStatus.Succeed)
                throw new InvalidOperationException(operation.Error);
        }

        /// <summary>判断资源是否纳入冒险场景的释放范围。</summary>
        /// <param name="address">YooAsset 清单中的逻辑资源地址。</param>
        internal static bool IsWorldAsset(string address) =>
            address.StartsWith("Map/", StringComparison.Ordinal) ||
            address.StartsWith("EnemyRigs/", StringComparison.Ordinal) ||
            address.StartsWith("SpineActors/Fight/", StringComparison.Ordinal) ||
            address.StartsWith("Reference/CombatEffects/", StringComparison.Ordinal);

        /// <summary>释放当前世界中未列入保留集合的资源，同时清除依赖这些资源的骨骼缓存。</summary>
        /// <param name="keep">切回营地时仍需保留的地址；null 表示释放所有符合条件的世界资源。</param>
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

        /// <summary>持有一次叠加加载的冒险场景，协调退出场景和世界资源回收。</summary>
        public sealed class JourneyScene
        {
            /// <summary>旅程场景的 YooAsset 句柄，由场景卸载流程使用。</summary>
            private readonly SceneHandle handle;

            /// <summary>保存旅程场景与对应的 YooAsset 加载句柄。</summary>
            /// <param name="handle">需由当前流程管理的资源句柄。</param>
            internal JourneyScene(SceneHandle handle) => this.handle = handle;

            /// <summary>由该句柄取得的 Unity 场景实例。</summary>
            public Scene Scene => handle.SceneObject;

            /// <summary>卸载旅程场景并处理场景资源的释放。</summary>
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
