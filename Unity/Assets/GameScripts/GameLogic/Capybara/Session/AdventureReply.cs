namespace CapybaraRebuild
{
    /// <summary>携带一次冒险请求的服务端回包，包括处理结果、权威存档版本和游戏日期。</summary>
    public sealed class AdventureReply
    {
        public int Error { get; }
        public string Message { get; }
        public long Revision { get; }
        public long GameDayTicks { get; }
        public string StateJson { get; }
        public string ResultJson { get; }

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
