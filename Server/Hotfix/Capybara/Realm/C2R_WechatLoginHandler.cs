namespace ET.Server
{
    /// <summary>在 Realm 处理微信登录请求并创建后续会话所需的响应。</summary>
    [MessageSessionHandler(SceneType.Realm)]
    public sealed class C2R_WechatLoginHandler : MessageSessionHandler<C2R_WechatLogin, R2C_Login>
    {
        /// <summary>在 Realm 验证微信登录凭证并返回进服信息。</summary>
        /// <param name="session">本次操作关联的会话。</param>
        /// <param name="request">本次处理的请求。</param>
        /// <param name="response">需要填充的协议响应。</param>
        protected override async ETTask Run(Session session, C2R_WechatLogin request, R2C_Login response)
        {
            if (session.GetComponent<SessionAcceptTimeoutComponent>() == null)
            {
                response.Error = ErrorCode.ERR_WechatLogin;
                response.Message = "当前连接已提交登录，请重新点击微信登录。";
                return;
            }

            // The WeChat exchange has its own timeout and can outlast the initial socket handshake.
            session.RemoveComponent<SessionAcceptTimeoutComponent>();
            long instanceId = session.InstanceId;
            var (account, message) = await WechatAccount.VerifyAsync(request.Code);
            if (session.InstanceId != instanceId)
                return;

            if (account == null)
            {
                response.Error = ErrorCode.ERR_WechatLogin;
                response.Message = message;
                C2R_LoginHandler.CloseSession(session).Coroutine();
                return;
            }

            await C2R_LoginHandler.IssueGateTicket(session, account, response);
        }
    }
}
