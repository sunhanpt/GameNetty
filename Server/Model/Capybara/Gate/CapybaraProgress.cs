using System;
using MongoDB.Bson.Serialization.Attributes;

namespace ET.Server
{
    /// <summary>一个玩家的持久化冒险进度，保存版本、快照以及最近一次成功命令的重放信息。</summary>
    [EnableClass]
    public sealed class CapybaraProgress
    {
        /// <summary>此进度所属玩家的标识。</summary>
        [BsonId]
        public long PlayerId { get; set; }
        /// <summary>存档修订号，修改命令据此检测并发或过期写入。</summary>
        public long Revision { get; set; }
        /// <summary>持久化的完整冒险存档。</summary>
        public string StateJson { get; set; }
        /// <summary>最近一次已提交的修改命令标识，用于识别重试。</summary>
        public string LastCommandId { get; set; }
        /// <summary>最近一次已提交命令的结果，供相同请求重放。</summary>
        public string LastResultJson { get; set; }

        /// <summary>将命令 ID 与影响玩法结果的请求参数组合，供服务端识别同一操作的重试。</summary>
        /// <param name="request">本次处理的请求。</param>
        /// <param name="commandId">用于识别同一次修改操作的命令标识。</param>
        public static string ReplayKey(C2G_CapybaraAdventure request, string commandId) =>
            FormattableString.Invariant($"{commandId}:{request.Action}/{request.Id}/{request.Option}/{request.Currency}/{request.Cost}/{request.Draws}");

        /// <summary>匹配刚提交的那次操作及其提交前版本，同时兼容只保存命令 ID 的旧记录。</summary>
        /// <param name="expectedRevision">客户端发起修改时所依据的存档修订号。</param>
        /// <param name="commandId">用于识别同一次修改操作的命令标识。</param>
        /// <param name="replayKey">判断命令重试时使用的幂等键。</param>
        public bool IsReplay(long expectedRevision, string commandId, string replayKey) =>
            Revision > 0 && Revision - 1 == expectedRevision && (LastCommandId == replayKey || LastCommandId == commandId);
    }
}
