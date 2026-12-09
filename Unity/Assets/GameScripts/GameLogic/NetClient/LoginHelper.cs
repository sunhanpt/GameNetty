namespace ET
{
    /// <summary>在主逻辑与网络 Fiber 之间发起登录，并选择平台身份来源。</summary>
    public static class LoginHelper
    {
        /// <summary>当前客户端是否应通过微信身份建立会话。</summary>
        public static bool UsesWechatAccount
        {
            get
            {
#if !UNITY_EDITOR && (MINIGAME_SUBPLATFORM_WEIXIN || TUANJIE_WEIXINMINIGAME || WEIXINMINIGAME)
                return RouterAddressComponentSystem.TryGetHttpsOrigin(
                    GameScripts.GameLogic.Main2NetClient_LoginHandler.GetRouterHost(), out _);
#else
                return false;
#endif
            }
        }

        /// <summary>通过客户端网络 Fiber 建立登录会话。</summary>
        /// <param name="root">主 Fiber 所属的 ET 场景。</param>
        /// <param name="account">用于登录的游戏账号。</param>
        /// <param name="password">账号登录凭证。</param>
        public static async ETTask<(long PlayerId, ClientSenderComponent Sender)> Login(Scene root, string account, string password)
        {
            root.RemoveComponent<ClientSenderComponent>();
            var sender = root.AddComponent<ClientSenderComponent>();
            EntityRef<ClientSenderComponent> senderRef = sender;
            try
            {
                long playerId = await sender.LoginAsync(account, password);
                sender = senderRef;
                if (sender == null)
                    throw new RpcException(ErrorCore.ERR_Cancel, "登录会话已关闭。");
                if (playerId == 0)
                    throw new RpcException(ErrorCore.ERR_RpcFail, "登录未返回有效的玩家 ID。");

                Log.Info($"Login success playerId:{playerId}");
                return (playerId, sender);
            }
            catch
            {
                ((ClientSenderComponent)senderRef)?.Dispose();
                throw;
            }
        }
    }
}
