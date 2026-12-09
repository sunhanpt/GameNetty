using System.Threading.Tasks;

namespace ET
{
    /// <summary>管理玩家登录期间的网络 Fiber，并转发主逻辑发起的消息。</summary>
    [EntitySystemOf(typeof(ClientSenderComponent))]
    [FriendOf(typeof(ClientSenderComponent))]
    public static partial class ClientSenderComponentSystem
    {
        /// <summary>响应 ET 组件创建，网络 Fiber 延后到登录时创建。</summary>
        /// <param name="self">当前主 Fiber 的客户端消息发送组件。</param>
        [EntitySystem]
        private static void Awake(this ClientSenderComponent self)
        {

        }
        
        /// <summary>组件销毁时安排移除关联的网络 Fiber。</summary>
        /// <param name="self">当前主 Fiber 的客户端消息发送组件。</param>
        [EntitySystem]
        private static void Destroy(this ClientSenderComponent self)
        {
            self.RemoveFiberAsync().Coroutine();
        }

        /// <summary>先清除已登记的 Fiber ID，再等待调度器移除旧 Fiber。</summary>
        /// <param name="self">当前主 Fiber 的客户端消息发送组件。</param>
        private static async ETTask RemoveFiberAsync(this ClientSenderComponent self)
        {
            if (self.fiberId == 0)
            {
                return;
            }

            int fiberId = self.fiberId;
            self.fiberId = 0;
            await FiberManager.Instance.Remove(fiberId);
        }

        /// <summary>等待网络 Fiber 退出后释放发送组件。</summary>
        /// <param name="self">当前主 Fiber 的客户端消息发送组件。</param>
        public static async ETTask DisposeAsync(this ClientSenderComponent self)
        {
            await self.RemoveFiberAsync();
            self.Dispose();
        }

        /// <summary>创建网络 Fiber 并办理登录；组件提前销毁时回收新建 Fiber。</summary>
        /// <param name="self">当前主 Fiber 的客户端消息发送组件。</param>
        /// <param name="account">用于登录的游戏账号。</param>
        /// <param name="password">账号登录凭证。</param>
        public static async ETTask<long> LoginAsync(this ClientSenderComponent self, string account, string password)
        {
            EntityRef<ClientSenderComponent> senderRef = self;
            int fiberId = await FiberManager.Instance.Create(SchedulerType.Main, 0, SceneType.NetClient, "");
            self = senderRef;
            if (self == null)
            {
                await FiberManager.Instance.Remove(fiberId);
                throw new RpcException(ErrorCore.ERR_Cancel, "登录会话已关闭。");
            }

            self.fiberId = fiberId;
            self.netClientActorId = new ActorId(self.Fiber().Process, fiberId);

            Main2NetClient_Login main2NetClientLogin = Main2NetClient_Login.Create();
            main2NetClientLogin.OwnerFiberId = self.Fiber().Id;
            main2NetClientLogin.Account = account;
            main2NetClientLogin.Password = password;
            using NetClient2Main_Login response = await self.Root().GetComponent<ProcessInnerSender>().Call(self.netClientActorId, main2NetClientLogin) as NetClient2Main_Login;
            if (response.Error != 0)
                throw new RpcException(response.Error, response.Message);
            return response.PlayerId;
        }

        /// <summary>把无需等待响应的消息交给网络 Fiber 发送。</summary>
        /// <param name="self">当前主 Fiber 的客户端消息发送组件。</param>
        /// <param name="message">要显示或返回的消息。</param>
        public static void Send(this ClientSenderComponent self, IMessage message)
        {
            A2NetClient_Message a2NetClientMessage = A2NetClient_Message.Create();
            a2NetClientMessage.MessageObject = message;
            self.Root().GetComponent<ProcessInnerSender>().Send(self.netClientActorId, a2NetClientMessage);
        }                                   

        /// <summary>在主 Fiber 等待网络 Fiber 转发的 RPC 结果。</summary>
        /// <param name="self">当前主 Fiber 的客户端消息发送组件。</param>
        /// <param name="request">本次处理的请求。</param>
        /// <param name="needException">是否将响应中的业务错误转换为异常。</param>
        public static async ETTask<IResponse> Call(this ClientSenderComponent self, IRequest request, bool needException = true)
        {
            A2NetClient_Request a2NetClientRequest = A2NetClient_Request.Create();
            a2NetClientRequest.MessageObject = request;
            using A2NetClient_Response a2NetClientResponse = await self.Root().GetComponent<ProcessInnerSender>().Call(self.netClientActorId, a2NetClientRequest) as A2NetClient_Response;
            IResponse response = a2NetClientResponse?.MessageObject;
            if (response == null)
            {
                int error = a2NetClientResponse?.Error ?? 0;
                throw new RpcException(error == 0 ? ErrorCore.ERR_RpcFail : error,
                    a2NetClientResponse?.Message ?? "网络会话未返回响应。");
            }
                        
            if (response.Error == ErrorCore.ERR_MessageTimeout)
            {
                throw new RpcException(response.Error, $"Rpc error: request, 注意Actor消息超时，请注意查看是否死锁或者没有reply: {request}, response: {response}");
            }

            if (needException && ErrorCore.IsRpcNeedThrowException(response.Error))
            {
                throw new RpcException(response.Error, $"Rpc error: {request}, response: {response}");
            }
            return response;
        }

    }
}
