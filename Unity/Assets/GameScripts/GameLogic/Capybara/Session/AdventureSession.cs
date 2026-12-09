using System;
using System.Threading.Tasks;
using static CapybaraRebuild.GameAssets;

namespace CapybaraRebuild
{
    /// <summary>管理一次冒险会话的存档版本和待确认命令，供界面恢复进度或重试操作。</summary>
    internal sealed class AdventureSession
    {
        /// <summary>将命令、预期修订号及幂等 ID 一起发送给服务端的委托。</summary>
        private readonly Func<AdventureCommand, long, string, Task<AdventureReply>> send;
        /// <summary>等待界面确认的修改请求，重试时沿用原命令 ID、版本和成功回调。</summary>
        private (AdventureCommand Command, long Revision, string Id, Action<AdventureResult> OnSuccess)? pending;

        /// <summary>客户端已接纳的服务端存档修订号。</summary>
        internal long Revision { get; set; }
        /// <summary>待确认命令对应的成功回调。</summary>
        internal Action<AdventureResult> PendingSuccess => pending?.OnSuccess;

        /// <summary>建立界面与服务端命令之间的会话。</summary>
        /// <param name="revision">本会话已接纳或即将接纳的存档修订号。</param>
        /// <param name="send">接收命令、预期修订号及幂等 ID 并返回服务端响应的发送函数。</param>
        internal AdventureSession(long revision, Func<AdventureCommand, long, string, Task<AdventureReply>> send)
        {
            Revision = revision;
            this.send = send;
        }

        /// <summary>读取当前存档快照；这个查询没有修改命令 ID。</summary>
        internal Task<AdventureReply> RequestSnapshotAsync() =>
            send(new AdventureCommand(JourneyAction.Snapshot), Revision, null);

        /// <summary>首次修改记录命令、版本、ID 和成功回调；有待确认操作时优先重发原请求。</summary>
        /// <param name="command">一次冒险玩法命令及其输入。</param>
        /// <param name="onSuccess">界面成功应用本次操作时执行的回调；重试沿用第一次传入的委托。</param>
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
        /// <param name="revision">本会话已接纳或即将接纳的存档修订号。</param>
        internal void AcceptSnapshot(long revision)
        {
            Revision = revision;
            pending = null;
        }

        /// <summary>依据服务器返回的游戏日期计算日差，使客户端跨日后仍按同一偏移显示游戏日期。</summary>
        /// <param name="serverDayTicks">服务端游戏日期的 DateTime ticks。</param>
        internal static Func<DateTime> GameDayClock(long serverDayTicks)
        {
            // 取得玩法计算每日进度使用的日期。
            static DateTime Today() => Adventure.GameDayAt(ET.TimeInfo.Instance.ClientNow());
            var offset = new DateTime(serverDayTicks) - Today();
            return () => Today() + offset;
        }

        /// <summary>验证快照结构，按存档类型准备所需配置，再构造可供界面读取的冒险状态。</summary>
        /// <param name="catalog">与当前会话版本匹配的配置目录。</param>
        /// <param name="reply">服务端返回的冒险响应。</param>
        /// <param name="report">可选的资源准备进度回调。</param>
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
