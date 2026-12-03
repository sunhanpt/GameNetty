namespace ET.Server
{
    [MessageSessionHandler(SceneType.Realm)]
    public sealed class C2R_WechatLoginHandler : MessageSessionHandler<C2R_WechatLogin, R2C_Login>
    {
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
