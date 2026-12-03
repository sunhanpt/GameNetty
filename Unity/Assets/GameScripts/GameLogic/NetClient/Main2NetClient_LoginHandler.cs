using System.Net;
using ET;
using System;
#if !UNITY_EDITOR && (MINIGAME_SUBPLATFORM_WEIXIN || TUANJIE_WEIXINMINIGAME || WEIXINMINIGAME)
using System.Threading.Tasks;
using WeChatWASM;
#endif
using UnityEngine;

namespace GameScripts.GameLogic
{
    [MessageHandler(SceneType.NetClient)]
    public class Main2NetClient_LoginHandler : MessageHandler<Scene, Main2NetClient_Login, NetClient2Main_Login>
    {
#if UNITY_EDITOR
        private static string LocalServerPreferenceKey => $"GameNetty.UseLocalServer:{UnityEngine.Application.dataPath}";

        public static bool UseLocalServer
        {
            get => UnityEditor.EditorPrefs.GetBool(LocalServerPreferenceKey, false);
            set => UnityEditor.EditorPrefs.SetBool(LocalServerPreferenceKey, value);
        }
#endif

        protected override async ETTask Run(Scene root, Main2NetClient_Login request, NetClient2Main_Login response)
        {
            root.RemoveComponent<RouterAddressComponent>();
            root.RemoveComponent<NetComponent>();
            root.RemoveComponent<NetWSComponent>();

            string routerHost = GetRouterHost();
            Log.Info($"login RouterManager {routerHost}");
            RouterAddressComponent routerAddressComponent =
                    root.AddComponent<RouterAddressComponent, string, int>(routerHost, ConstValue.RouterHttpPort);
            await routerAddressComponent.Init();

            root.GetComponent<FiberParentComponent>().ParentFiberId = request.OwnerFiberId;
            NetWSComponent netWs = root.AddComponent<NetWSComponent>();

            IRequest realmRequest = null;
            string realmSelector = request.Account;
#if !UNITY_EDITOR && (MINIGAME_SUBPLATFORM_WEIXIN || TUANJIE_WEIXINMINIGAME || WEIXINMINIGAME)
            if (routerAddressComponent.RouterManagerOrigin != null)
            {
                string code = await RequestWechatCode(root);
                if (string.IsNullOrWhiteSpace(code))
                {
                    response.Error = ErrorCode.ERR_WechatLogin;
                    response.Message = "未能取得微信登录凭证，请重试。";
                    return;
                }

                C2R_WechatLogin wechatRequest = C2R_WechatLogin.Create();
                wechatRequest.Code = code;
                realmRequest = wechatRequest;
                realmSelector = RandomGenerator.RandUInt32().ToString();
            }
#endif
            if (realmRequest == null)
            {
                C2R_Login accountRequest = C2R_Login.Create();
                accountRequest.Account = request.Account;
                accountRequest.Password = request.Password;
                realmRequest = accountRequest;
            }

            IPEndPoint innerRealm = routerAddressComponent.GetRealmAddress(realmSelector);

            R2C_Login r2CLogin;
            using (Session session = CreateLoginSession(netWs, routerAddressComponent, innerRealm))
            {
                await WaitWebsocketAsync(root);
                r2CLogin = (R2C_Login)await session.Call(realmRequest, 15000);
            }

            if (r2CLogin.Error != 0)
            {
                response.Error = r2CLogin.Error;
                response.Message = r2CLogin.Message;
                return;
            }

            IPEndPoint innerGate = NetworkHelper.ToIPEndPoint(r2CLogin.Address);
            Session gateSession = CreateLoginSession(netWs, routerAddressComponent, innerGate);
            await WaitWebsocketAsync(root);
            gateSession.AddComponent<ClientSessionErrorComponent>();
            root.AddComponent<SessionComponent>().Session = gateSession;
            C2G_LoginGate c2GLoginGate = C2G_LoginGate.Create();
            c2GLoginGate.Key = r2CLogin.Key;
            c2GLoginGate.GateId = r2CLogin.GateId;
            G2C_LoginGate g2CLoginGate = (G2C_LoginGate)await gateSession.Call(c2GLoginGate, 15000);

            if (g2CLoginGate.Error != 0 || g2CLoginGate.PlayerId == 0)
            {
                throw new RpcException(g2CLoginGate.Error != 0 ? g2CLoginGate.Error : ErrorCore.ERR_RpcFail, g2CLoginGate.Message);
            }

            gateSession.AddComponent<PingComponent>();
            response.PlayerId = g2CLoginGate.PlayerId;
            Log.Info("登陆gate成功!");
            await ETTask.CompletedTask;
        }

#if !UNITY_EDITOR && (MINIGAME_SUBPLATFORM_WEIXIN || TUANJIE_WEIXINMINIGAME || WEIXINMINIGAME)
        private static async ETTask<string> RequestWechatCode(Scene root)
        {
            var result = new TaskCompletionSource<string>();
            ExpireWechatCodeRequest(root, result).Coroutine();
            WX.InitSDK(_ =>
            {
                if (result.Task.IsCompleted)
                    return;

                try
                {
                    WX.Login(new LoginOption
                    {
                        success = reply => result.TrySetResult(reply.code),
                        fail = failure => result.TrySetResult(null)
                    });
                }
                catch (Exception error)
                {
                    Log.Warning($"WeChat SDK login failed ({error.GetType().Name}).");
                    result.TrySetResult(null);
                }
            });
            return await result.Task;
        }

        private static async ETTask ExpireWechatCodeRequest(Scene root, TaskCompletionSource<string> result)
        {
            await root.GetComponent<TimerComponent>().WaitAsync(10000);
            result.TrySetResult(null);
        }
#endif

        private static Session CreateLoginSession(NetWSComponent netWs, RouterAddressComponent router, IPEndPoint innerAddress)
        {
            string webSocketUrl = router.GetLoginWebSocketUrl(innerAddress.Port);
            IPEndPoint address = webSocketUrl == null
                ? new IPEndPoint(router.RouterManagerIPAddress, innerAddress.Port)
                : innerAddress;
            Log.Info($"login websocket {webSocketUrl ?? address.ToString()}");
            return netWs.Create(address, webSocketUrl);
        }

        internal static string GetRouterHost()
        {
#if UNITY_EDITOR
            if (UseLocalServer)
            {
                return IPAddress.Loopback.ToString();
            }
#endif
            // NetClient runs on the Unity main scheduler, where Resources can be accessed.
            string configuredHost = Resources.Load<TextAsset>("GameNettyRouterHost")?.text.Trim();
            return string.IsNullOrEmpty(configuredHost) ? IPAddress.Loopback.ToString() : configuredHost;
        }

        private static async ETTask WaitWebsocketAsync(Scene root)
        {
            await root.GetComponent<TimerComponent>().WaitAsync(300);
        }
    }
}
