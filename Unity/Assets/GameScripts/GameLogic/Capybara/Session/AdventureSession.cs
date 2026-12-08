using System;
using System.Threading.Tasks;
using static CapybaraRebuild.GameAssets;

namespace CapybaraRebuild
{
    /// <summary>管理一次冒险会话的存档版本和待确认命令，供界面恢复进度或重试操作。</summary>
    internal sealed class AdventureSession
    {
        private readonly Func<AdventureCommand, long, string, Task<AdventureReply>> send;
        private (AdventureCommand Command, long Revision, string Id, Action<AdventureResult> OnSuccess)? pending;

        internal long Revision { get; set; }
        internal Action<AdventureResult> PendingSuccess => pending?.OnSuccess;

        internal AdventureSession(long revision, Func<AdventureCommand, long, string, Task<AdventureReply>> send)
        {
            Revision = revision;
            this.send = send;
        }

        /// <summary>读取当前存档快照；这个查询没有修改命令 ID。</summary>
        internal Task<AdventureReply> RequestSnapshotAsync() =>
            send(new AdventureCommand(JourneyAction.Snapshot), Revision, null);

        /// <summary>首次修改记录命令、版本、ID 和成功回调；有待确认操作时优先重发原请求。</summary>
        internal Task<AdventureReply> SendOrRetryAsync(AdventureCommand command, Action<AdventureResult> onSuccess)
        {
            // 收到回包后，界面资源也可能加载失败。直到界面接纳快照，重试都沿用原命令 ID。
            if (!pending.HasValue && command.Action != JourneyAction.Snapshot)
                pending = (command, Revision, Guid.NewGuid().ToString("N"), onSuccess);

            return pending is { } request
                ? send(request.Command, request.Revision, request.Id)
                : send(command, Revision, null);
        }

        /// <summary>界面成功接纳快照后推进版本，并清除待确认命令与回调。</summary>
        internal void AcceptSnapshot(long revision)
        {
            Revision = revision;
            pending = null;
        }

        /// <summary>依据服务器返回的游戏日期计算日差，使客户端跨日后仍按同一偏移显示游戏日期。</summary>
        internal static Func<DateTime> GameDayClock(long serverDayTicks)
        {
            static DateTime Today() => Adventure.GameDayAt(ET.TimeInfo.Instance.ClientNow());
            var offset = new DateTime(serverDayTicks) - Today();
            return () => Today() + offset;
        }

        /// <summary>验证快照结构，按存档类型准备所需配置，再构造可供界面读取的冒险状态。</summary>
        internal static async Task<Adventure> ReadSnapshotAsync(AdventureCatalog catalog, AdventureReply reply,
            Action<string> report)
        {
            var save = AdventureCatalog.Read<Save>(reply.StateJson);
            if (save?.version != 1 || save.profile == null)
                throw new InvalidOperationException("Invalid adventure snapshot.");
            await PrepareAdventureConfigAsync(report);
            if (save.run != null && save.run.challengeMode != 0)
                await PrepareChallengeConfigAsync(report);
            return new Adventure(catalog.Data, save, null, GameDayClock(reply.GameDayTicks));
        }
    }
}
