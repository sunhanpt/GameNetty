namespace ET
{
    public static class LoginHelper
    {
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
