using System;
using MongoDB.Bson.Serialization.Attributes;

namespace ET.Server
{
    /// <summary>一个玩家的持久化冒险进度，保存版本、快照以及最近一次成功命令的重放信息。</summary>
    [EnableClass]
    public sealed class CapybaraProgress
    {
        [BsonId]
        public long PlayerId { get; set; }
        public long Revision { get; set; }
        public string StateJson { get; set; }
        public string LastCommandId { get; set; }
        public string LastResultJson { get; set; }

        /// <summary>将命令 ID 与影响玩法结果的请求参数组合，供服务端识别同一操作的重试。</summary>
        public static string ReplayKey(C2G_CapybaraAdventure request, string commandId) =>
            FormattableString.Invariant($"{commandId}:{request.Action}/{request.Id}/{request.Option}/{request.Currency}/{request.Cost}/{request.Draws}");

        /// <summary>匹配刚提交的那次操作及其提交前版本，同时兼容只保存命令 ID 的旧记录。</summary>
        public bool IsReplay(long expectedRevision, string commandId, string replayKey) =>
            Revision > 0 && Revision - 1 == expectedRevision && (LastCommandId == replayKey || LastCommandId == commandId);
    }
}
