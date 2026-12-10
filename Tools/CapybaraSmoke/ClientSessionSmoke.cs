using System.Reflection;
using CapybaraRebuild;
using ET;

/// <summary>在真实 ET 实体和事件系统中向客户端会话交付可控响应，验证提交、重试和退出时序。</summary>
internal static class ClientSessionSmoke
{
    /// <summary>记录订阅者实际观察到的来源、修订号和待确认状态，单次运行独占。</summary>
    internal static readonly List<(AdventureChange Change, long Revision, bool Pending)> Observed = new();

    /// <summary>从摘要开始，经过详细资料、断线重发、拒绝、过期响应和退出后的迟到回包。</summary>
    internal static async Task Run()
    {
        using var world = World.Instance;
        world.AddSingleton(new Options { Process = 1, LogLevel = 5 });
        world.AddSingleton<Logger>();
        world.AddSingleton<TimeInfo>();
        world.AddSingleton<IdGenerater>();
        world.AddSingleton<ObjectPool>();
        world.AddSingleton<CodeTypes, Assembly[]>(new[] { typeof(ClientSessionSmoke).Assembly });
        world.AddSingleton<EntitySystemSingleton>();
        world.AddSingleton<EventSystem>();
        using var fiber = CreateMainFiber();
        var session = fiber.Root.AddComponent<AdventureSession>();
        var catalog = AdventureCatalog.Server;
        var day = DateTime.Today.Ticks;
        var save = new Save { profile = new Profile { gold = 10, campChapter = 1 } };
        var requests = new List<(AdventureCommand Command, long Revision, string Id)>();
        var response = new TaskCompletionSource<AdventureReply>();
        var command = new AdventureCommand(JourneyAction.Rest);
        var summary = new CampSummary(new CampOverviewData { Gold = 5, ChapterId = 1, ResumePhase = (int)Phase.Skill });

        // 每次返回测试指定的任务，便于把重试或退出准确安排在回包前。
        Task<AdventureReply> Send(AdventureCommand input, long revision, string id)
        {
            requests.Add((input, revision, id));
            return response.Task;
        }

        // 按 Gate 的响应结构生成指定版本的测试快照。
        AdventureReply Reply(long revision, int error = 0) => new(error, error == 0 ? null : "版本冲突",
            revision, day, AdventureCatalog.Write(save), error == 0 ? "{}" : null);

        await session.InitializeAsync(catalog, summary, 1,
            () => Task.FromResult((save.profile, 2L, day, Phase.Skill)), Send, null);
        Check(session.Current.Game.Profile.gold == 5 && session.Current.Resume == Phase.Skill, "营地摘要");
        await session.EnsureProfileAsync();
        Check(session.Current.Game.Profile.gold == 10 && session.Current.Overview == null, "按需角色资料");
        var request = session.ExecuteAsync(command, false, null);
        await Fails<InvalidOperationException>(session.ExecuteAsync(command, false, null));
        response.SetException(new IOException("模拟回包丢失"));
        await Fails<IOException>(request);
        Check(session.Pending.HasValue && session.Current.Revision == 2 && Observed.Count == 2, "失败不提交");
        await Fails<InvalidOperationException>(session.ExecuteAsync(new AdventureCommand(JourneyAction.Snapshot), false, null));
        response = new TaskCompletionSource<AdventureReply>();
        response.SetResult(Reply(3));
        var accepted = await session.ExecuteAsync(command, true, null);
        Check(requests.Count == 2 && requests[0].Equals(requests[1]) && Guid.TryParseExact(requests[0].Id, "N", out _),
            "重试必须复用命令、版本和 ID");
        Check(accepted.Result != null && accepted.Error == null && session.Current.Revision == 3, "接纳命令");

        response = new TaskCompletionSource<AdventureReply>();
        response.SetResult(Reply(5, 210104));
        var rejected = await session.ExecuteAsync(command, false, null);
        Check(rejected.Result == null && rejected.Error == "版本冲突" && session.Current.Revision == 5, "拒绝仍提交权威快照");
        var snapshot = new AdventureCommand(JourneyAction.Snapshot);
        response = new TaskCompletionSource<AdventureReply>();
        response.SetResult(Reply(4));
        await Fails<InvalidOperationException>(session.ExecuteAsync(snapshot, false, null));
        Check(session.Current.Revision == 5 && Observed.Count == 4, "过期快照不覆盖已提交状态");

        response = new TaskCompletionSource<AdventureReply>();
        response.SetResult(Reply(5));
        await session.ExecuteAsync(snapshot, false, null);
        Check(requests.Last().Id == null && Observed.SequenceEqual(new[] {
            (AdventureChange.Overview, 1L, false), (AdventureChange.Profile, 2L, false),
            (AdventureChange.Command, 3L, false), (AdventureChange.Command, 5L, false),
            (AdventureChange.Restore, 5L, false) }), "主场景收到且只收到每次有效提交");

        // 模拟资源等待期间仍持有上一步的显示快照，核对战报、落点和权威进度的交付。
        var previousDisplay = session.Current;
        response = new TaskCompletionSource<AdventureReply>();
        response.SetResult(new AdventureReply(0, null, 6, day, AdventureCatalog.Write(save), "{"));
        var spin = new AdventureCommand(JourneyAction.SpinWheel);
        await Fails<System.Text.Json.JsonException>(session.ExecuteAsync(spin, false, null));
        Check(session.Current == previousDisplay && Observed.Count == 5, "损坏的结果不能提前推进进度");
        var firstSpin = requests.Last();
        await Fails<InvalidOperationException>(session.ExecuteAsync(command, true, null));
        response = new TaskCompletionSource<AdventureReply>();
        response.SetResult(new AdventureReply(0, null, 6, day, AdventureCatalog.Write(save), "{\"wheelIndex\":2}"));
        var wheel = await session.ExecuteAsync(spin, true, null);
        Check(wheel.Result.wheelIndex == 2 && requests.Last().Equals(firstSpin) && previousDisplay.Revision == 5,
            "重试交付原转盘落点，旧显示快照保持原版本");
        response = new TaskCompletionSource<AdventureReply>();
        response.SetResult(new AdventureReply(0, null, 7, day, AdventureCatalog.Write(save), "{\"round\":{\"number\":2}}"));
        var battle = await session.ExecuteAsync(new AdventureCommand(JourneyAction.PlayRound), false, null);
        Check(battle.Result.round.number == 2 && session.Current.Revision == 7, "战报随权威状态交付");

        var official = session.Saved;
        var requestCount = requests.Count;
        var testGame = new Adventure(catalog.Data, null, null);
        session.SetPreview(testGame);
        var opening = await session.ExecuteAsync(new AdventureCommand(JourneyAction.ReplayOpening, 1), false, null);
        Check(opening.Result != null && session.Current.Game.Phase == Phase.Skill && session.Saved == official,
            "GM 命令只改变临时档");
        session.SetPreview(null);
        Check(session.Current == official && requests.Count == requestCount, "退出 GM 恢复正式状态且不发送 RPC");
        int beforeLogout = Observed.Count;

        response = new TaskCompletionSource<AdventureReply>();
        var late = session.ExecuteAsync(command, false, null);
        session.Dispose();
        var replacement = fiber.Root.AddComponent<AdventureSession>();
        response.SetResult(Reply(8));
        await Fails<OperationCanceledException>(late);
        Check(Observed.Count == beforeLogout && replacement.Current == null, "已退出会话的回包不能写入新会话");
        Console.WriteLine("PASS client snapshot commits, ET notifications, retry identity, concurrent requests, stale replies, wheel and battle results, GM isolation and logout.");
    }

    /// <summary>在独立的测试进程创建 ET 主场景，按服务端日志组件的约定从 Bin 解析日志配置。</summary>
    private static Fiber CreateMainFiber()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "Config", "NLog", "NLog.config")))
            root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("找不到工程的 NLog 配置。");
        string previous = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = Path.Combine(root.FullName, "Bin");
            return (Fiber)Activator.CreateInstance(typeof(Fiber), BindingFlags.NonPublic | BindingFlags.Instance,
                null, new object[] { 1, 0, SceneType.Main, "ClientSessionSmoke" }, null);
        }
        finally
        {
            Environment.CurrentDirectory = previous;
        }
    }

    /// <summary>要求等待的请求以指定异常结束。</summary>
    /// <param name="task">预期失败的操作。</param>
    private static async Task Fails<T>(Task task) where T : Exception
    {
        try { await task; }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }

    /// <summary>断言测试条件，失败时中止冒烟。</summary>
    /// <param name="condition">应当成立的条件。</param>
    /// <param name="description">对应的业务约束。</param>
    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
    }
}

/// <summary>测试进程的主场景订阅者，在事件到达的那一刻读取组件状态。</summary>
[Event(SceneType.Main)]
internal sealed class SessionSmokeObserver : AEvent<Scene, AdventureStateChanged>
{
    /// <summary>记录提交的可见顺序及待确认命令是否已清除。</summary>
    /// <param name="scene">运行该会话的主场景。</param>
    /// <param name="change">刚完成的状态提交。</param>
    protected override async ETTask Run(Scene scene, AdventureStateChanged change)
    {
        AdventureSession session = change.Session;
        ClientSessionSmoke.Observed.Add((change.Kind, session.Current.Revision, session.Pending.HasValue));
        await ETTask.CompletedTask;
    }
}

namespace CapybaraRebuild
{
    /// <summary>冒烟程序使用同一批内嵌 Luban 配置，配置准备在进程内立即完成。</summary>
    internal static class GameAssets
    {
        /// <summary>冒烟工程已内嵌常规配置正文。</summary>
        /// <param name="report">模拟加载时可选的进度回调。</param>
        internal static Task PrepareAdventureConfigAsync(Action<string> report) => Task.CompletedTask;
        /// <summary>冒烟工程已内嵌挑战配置正文。</summary>
        /// <param name="report">模拟加载时可选的进度回调。</param>
        internal static Task PrepareChallengeConfigAsync(Action<string> report) => Task.CompletedTask;
    }
}
