using MemoryPack;
using System.Collections.Generic;

namespace ET
{
    [MemoryPackable]
    [Message(WechatLoginMessage.C2R_WechatLogin)]
    [ResponseType(nameof(R2C_Login))]
    public partial class C2R_WechatLogin : MessageObject, ISessionRequest
    {
        public static C2R_WechatLogin Create(bool isFromPool = false)
        {
            return ObjectPool.Instance.Fetch(typeof(C2R_WechatLogin), isFromPool) as C2R_WechatLogin;
        }

        [MemoryPackOrder(0)]
        public int RpcId { get; set; }

        [MemoryPackOrder(1)]
        public string Code { get; set; }

        public override void Dispose()
        {
            if (!this.IsFromPool)
            {
                return;
            }

            this.RpcId = default;
            this.Code = default;

            ObjectPool.Instance.Recycle(this);
        }
    }

    public static class WechatLoginMessage
    {
        public const ushort C2R_WechatLogin = 11201;
    }
}