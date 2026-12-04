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

        public static async ETTask<long> Login(Scene root, string account, string password)
        {
            root.RemoveComponent<ClientSenderComponent>();
            
            ClientSenderComponent clientSenderComponent = root.AddComponent<ClientSenderComponent>();
            
            long playerId = await clientSenderComponent.LoginAsync(account, password);
            if (playerId == 0)
            {
                throw new RpcException(ErrorCore.ERR_RpcFail, "登录未返回有效的玩家 ID。");
            }
            
            Log.Info($"Login success playerId:{playerId}");
            return playerId;
        }
    }
}
