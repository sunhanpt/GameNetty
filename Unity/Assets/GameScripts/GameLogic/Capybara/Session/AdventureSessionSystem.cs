using System;
using System.Threading.Tasks;
using CapybaraRebuild;

namespace ET
{
    /// <summary>在主 Fiber 上读取并提交登录会话的权威状态，确认成功后通知订阅者。</summary>
    [EntitySystemOf(typeof(AdventureSession))]
    public static partial class AdventureSessionSystem
    {
        /// <summary>初始化当前登录的读写入口，准备规则配置后提交营地首屏。</summary>
        /// <param name="self">挂在本次登录发送组件上的新会话。</param>
        /// <param name="catalog">与服务端摘要匹配的配置目录。</param>
        /// <param name="summary">已脱离协议对象生命周期的营地摘要。</param>
        /// <param name="revision">摘要对应的存档修订号。</param>
        /// <param name="profile">按需读取详细角色资料。</param>
        /// <param name="send">发送命令，重试沿用首次请求的版本和 ID。</param>
        /// <param name="report">可选的配置加载进度回调。</param>
        public static async Task InitializeAsync(this AdventureSession self, AdventureCatalog catalog,
            CampSummary summary, long revision, Func<Task<(Profile, long, long, Phase)>> profile,
            Func<AdventureCommand, long, string, Task<AdventureReply>> send, Action<string> report)
        {
            EntityRef<AdventureSession> owner = self;
            await GameAssets.PrepareAdventureConfigAsync(report);
            self = Require(owner);
            self.Catalog = catalog;
            self.ReadProfile = profile;
            self.Send = send;
            var entry = new Profile { campChapter = summary.ChapterId, highest = summary.ChapterId,
                petId = summary.PetId, stamina = summary.Stamina, gold = summary.Gold };
            var game = new Adventure(catalog.Data, new Save { profile = entry }, null);
            self.Commit(new AdventureSnapshot(game, revision, summary.Resume, summary), AdventureChange.Overview);
        }

        /// <summary>按需以完整角色资料替换摘要，保留服务端指示的待恢复阶段。</summary>
        /// <param name="self">当前已登录的冒险会话。</param>
        internal static async Task EnsureProfileAsync(this AdventureSession self)
        {
            if (self == null || self.IsDisposed) throw new OperationCanceledException("登录会话已关闭。");
            if (self.Current.Overview == null) return;
            var owner = Begin(self, false);
            try
            {
                var details = await self.ReadProfile();
                self = Require(owner);
                var game = new Adventure(self.Catalog.Data, new Save { profile = details.Profile }, null, GameDayClock(details.Day));
                self.Commit(new AdventureSnapshot(game, details.Revision, details.Resume), AdventureChange.Profile);
            }
            finally
            {
                End(owner);
            }
        }

        /// <summary>读取或修改一次进度。先完成数据与配置校验，再整体提交并通知；演出由调用者消费。</summary>
        /// <param name="self">本次登录所属的会话。</param>
        /// <param name="command">操作及业务参数，Snapshot 表示只读取进度。</param>
        /// <param name="retry">确认前失败时重放首次命令及其 ID。</param>
        /// <param name="report">可选的配置准备进度回调。</param>
        internal static async Task<(AdventureResult Result, string Error)> ExecuteAsync(this AdventureSession self,
            AdventureCommand command, bool retry, Action<string> report)
        {
            var owner = Begin(self, retry);
            try
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (self.Preview != null)
                {
                    var local = self.Preview.Game.Execute(command, Environment.TickCount);
                    self.Notify(AdventureChange.Command);
                    return (local, null);
                }
#endif
                if (self.Pending is { } pending && !pending.Command.Equals(command))
                    throw new InvalidOperationException("重试必须沿用原冒险命令。");
                if (command.Action != JourneyAction.Snapshot && !self.Pending.HasValue)
                    self.Pending = (command, self.Saved.Revision, Guid.NewGuid().ToString("N"));
                (AdventureCommand Command, long Revision, string Id) request = self.Pending ?? (command, self.Saved.Revision, null);
                bool readOnly = request.Command.Action == JourneyAction.Snapshot;
                var reply = await self.Send(request.Command, request.Revision, request.Id);
                self = Require(owner);
                if (string.IsNullOrWhiteSpace(reply.StateJson) || (readOnly && reply.Error != 0))
                    throw new InvalidOperationException(string.IsNullOrWhiteSpace(reply.Message) ? "服务器未返回有效进度。" : reply.Message);

                var save = AdventureCatalog.Read<Save>(reply.StateJson);
                if (save?.version != 1 || save.profile == null)
                    throw new InvalidOperationException("服务器存档格式无效。");
                if (save.run != null && save.run.challengeMode != 0)
                {
                    await GameAssets.PrepareChallengeConfigAsync(report);
                    self = Require(owner);
                }
                var next = new Adventure(self.Catalog.Data, save, null, GameDayClock(reply.GameDayTicks));
                AdventureResult result = null;
                if (reply.Error == 0 && !readOnly)
                {
                    // 兼容只返回存档的旧响应；有结果正文时须完整解析后再确认。
                    result = string.IsNullOrEmpty(reply.ResultJson) ? new AdventureResult() :
                        AdventureCatalog.Read<AdventureResult>(reply.ResultJson) ?? throw new InvalidOperationException("命令结果无效。");
                }
                // 结果和快照必须在同一请求内完成解析，避免推进版本后丢失演出。
                // 拒绝也可能附带最新进度，统一接纳该快照；只有成功的修改才交付战报或奖励。
                self.Commit(new AdventureSnapshot(next, reply.Revision), readOnly ? AdventureChange.Restore : AdventureChange.Command);
                return (result, reply.Error == 0 ? null : reply.Message ?? "服务器拒绝了该操作。");
            }
            finally
            {
                End(owner);
            }
        }

        /// <summary>占用本会话的读写位置，防止并发命令或查询覆盖待确认的写操作。</summary>
        /// <param name="self">请求所属的当前会话。</param>
        /// <param name="retry">仅显式恢复操作可以接管待确认请求。</param>
        private static EntityRef<AdventureSession> Begin(AdventureSession self, bool retry)
        {
            if (self == null || self.IsDisposed) throw new OperationCanceledException("登录会话已关闭。");
            if (self.InFlight || (self.Pending.HasValue && !retry))
                throw new InvalidOperationException("上一次冒险操作尚未结束。");
            self.InFlight = true;
            return self;
        }

        /// <summary>跨异步边界后重新取得原会话，阻止迟到的响应写入新账号。</summary>
        /// <param name="owner">发起操作时捕获的实体引用。</param>
        private static AdventureSession Require(EntityRef<AdventureSession> owner) =>
            (AdventureSession)owner ?? throw new OperationCanceledException("登录会话已关闭。");

        /// <summary>仅为仍存活的原会话释放读写位置。</summary>
        /// <param name="owner">开始操作时保留的实体引用。</param>
        private static void End(EntityRef<AdventureSession> owner)
        {
            AdventureSession session = owner;
            if (session != null) session.InFlight = false;
        }

        /// <summary>在一个主 Fiber 步骤内校验修订号、替换状态、确认操作并发布事件。</summary>
        /// <param name="self">正在提交的登录会话。</param>
        /// <param name="next">已完成解析和规则配置准备的新状态。</param>
        /// <param name="kind">订阅者用来区分资料与命令的提交来源。</param>
        private static void Commit(this AdventureSession self, AdventureSnapshot next, AdventureChange kind)
        {
            if (next.Revision < (self.Saved?.Revision ?? 0))
                throw new InvalidOperationException("收到过期的冒险进度。");
            self.Saved = next;
            self.Pending = null;
            self.Notify(kind);
        }

        /// <summary>在会话所属主场景发布已提交事件，未打开的界面在下次绑定时直接读取当前状态。</summary>
        /// <param name="self">产生通知的冒险数据组件。</param>
        /// <param name="kind">状态变化来源。</param>
        private static void Notify(this AdventureSession self, AdventureChange kind) =>
            EventSystem.Instance.Publish(self.Root(), new AdventureStateChanged { Session = self, Kind = kind });

        /// <summary>用服务端游戏日与本地游戏日的偏差构造可随日期推进的读取时钟。</summary>
        /// <param name="serverDayTicks">服务端游戏日的 DateTime ticks。</param>
        private static Func<DateTime> GameDayClock(long serverDayTicks)
        {
            // 复用服务端规则中的跨日边界。
            static DateTime Today() => Adventure.GameDayAt(TimeInfo.Instance.ClientNow());
            var offset = new DateTime(serverDayTicks) - Today();
            return () => Today() + offset;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>切换本地测试档并发布变更；传入空值时重新显示服务端状态。</summary>
        /// <param name="self">保管正式存档和临时测试档的会话。</param>
        /// <param name="preview">独立于正式存档的临时冒险，空值表示退出测试。</param>
        internal static void SetPreview(this AdventureSession self, Adventure preview)
        {
            if (self.InFlight || self.Pending.HasValue) throw new InvalidOperationException("当前进度正在同步。");
            self.Preview = preview == null ? null : new AdventureSnapshot(preview, self.Saved.Revision);
            self.Notify(AdventureChange.Preview);
        }
#endif
    }
}
