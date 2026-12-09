namespace CapybaraRebuild
{
    /// <summary>携带一次冒险请求的服务端回包，包括处理结果、权威存档版本和游戏日期。</summary>
    public sealed class AdventureReply
    {
        /// <summary>本次请求返回的业务错误码。</summary>
        public int Error { get; }
        /// <summary>服务端随响应返回的提示文字。</summary>
        public string Message { get; }
        /// <summary>本次响应关联的服务端存档修订号。</summary>
        public long Revision { get; }
        /// <summary>服务端游戏日期的 DateTime ticks。</summary>
        public long GameDayTicks { get; }
        /// <summary>服务端存档快照的 JSON 正文。</summary>
        public string StateJson { get; }
        /// <summary>本次命令产生的战斗回放、奖励等结果正文。</summary>
        public string ResultJson { get; }

        /// <summary>保存一次冒险请求的状态、版本和回放结果。</summary>
        /// <param name="error">失败时使用的错误信息或错误码。</param>
        /// <param name="message">要显示或返回的消息。</param>
        /// <param name="revision">当前操作关联的存档修订号。</param>
        /// <param name="gameDayTicks">服务端游戏日的 DateTime ticks。</param>
        /// <param name="stateJson">冒险存档的 JSON 正文。</param>
        /// <param name="resultJson">命令结果的 JSON 正文。</param>
        public AdventureReply(int error, string message, long revision, long gameDayTicks, string stateJson, string resultJson)
        {
            Error = error;
            Message = message;
            Revision = revision;
            GameDayTicks = gameDayTicks;
            StateJson = stateJson;
            ResultJson = resultJson;
        }
    }
}
