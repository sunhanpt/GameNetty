namespace ET
{
    /// <summary>记录主 Fiber 与当前客户端网络 Fiber 的对应关系。</summary>
    [ComponentOf(typeof(Scene))]
    public class ClientSenderComponent: Entity, IAwake, IDestroy
    {
        /// <summary>登录创建的客户端网络 Fiber 标识；0 表示尚未关联或已请求移除。</summary>
        public int fiberId;

        /// <summary>主 Fiber 向客户端网络 Fiber 发送消息使用的 Actor 地址。</summary>
        public ActorId netClientActorId;
    }
}