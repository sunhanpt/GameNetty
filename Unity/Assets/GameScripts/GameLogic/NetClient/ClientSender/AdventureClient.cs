using System;
using System.Threading.Tasks;
using CapybaraRebuild;

namespace ET
{
    /// <summary>封装营地查询及冒险修改命令的客户端 RPC。</summary>
    public static class AdventureClient
    {
        /// <summary>请求进入营地主界面需要的摘要。</summary>
        /// <param name="sender">当前会话的消息发送组件。</param>
        /// <param name="catalogVersion">客户端所用的玩法配置版本。</param>
        public static async ETTask<(CampOverviewData View, long Revision)> ReadCampOverviewAsync(EntityRef<ClientSenderComponent> sender, string catalogVersion)
        {
            using var request = C2G_CampOverview.Create();
            request.CatalogVersion = catalogVersion;
            using var response = await CallAsync<G2C_CampOverview>(sender, request);
            if (response.Error != 0) throw new RpcException(response.Error, response.Message);
            return (response.View ?? throw new InvalidOperationException("Missing camp overview."), response.Revision);
        }

        /// <summary>请求营地的详细养成存档。</summary>
        /// <param name="sender">当前会话的消息发送组件。</param>
        /// <param name="catalogVersion">客户端所用的玩法配置版本。</param>
        public static async Task<(Profile Profile, long Revision, long Day, Phase Resume)> ReadCampProfileAsync(
            EntityRef<ClientSenderComponent> sender, string catalogVersion)
        {
            using var request = C2G_CampProfile.Create();
            request.CatalogVersion = catalogVersion;
            using var response = await CallAsync<G2C_CampProfile>(sender, request);
            if (response.Error != 0) throw new RpcException(response.Error, response.Message);
            var profile = AdventureCatalog.Read<Profile>(response.ProfileJson) ?? throw new InvalidOperationException("Missing camp profile.");
            return (profile, response.Revision, response.GameDayTicks, (Phase)response.ResumePhase);
        }

        /// <summary>将网络命令的回复转换为界面可消费的结果。</summary>
        /// <param name="sender">当前会话的消息发送组件。</param>
        /// <param name="catalogVersion">客户端所用的玩法配置版本。</param>
        /// <param name="command">一次冒险玩法命令及其输入。</param>
        /// <param name="revision">当前操作关联的存档修订号。</param>
        /// <param name="commandId">用于识别同一次修改操作的命令标识。</param>
        public static async Task<AdventureReply> SendForViewAsync(EntityRef<ClientSenderComponent> sender, string catalogVersion,
                AdventureCommand command, long revision, string commandId)
        {
            return await SendAsync(sender, catalogVersion, command, revision, commandId);
        }

        /// <summary>发送冒险命令并等待服务端回包。</summary>
        /// <param name="senderRef">异步等待后用于重新获取发送组件的实体引用。</param>
        /// <param name="catalogVersion">客户端所用的玩法配置版本。</param>
        /// <param name="command">一次冒险玩法命令及其输入。</param>
        /// <param name="revision">当前操作关联的存档修订号。</param>
        /// <param name="commandId">用于识别同一次修改操作的命令标识。</param>
        private static async ETTask<AdventureReply> SendAsync(EntityRef<ClientSenderComponent> senderRef, string catalogVersion,
                AdventureCommand command, long revision, string commandId)
        {
            using var request = C2G_CapybaraAdventure.Create();
            request.CatalogVersion = catalogVersion;
            request.CommandId = commandId;
            request.ExpectedRevision = revision;
            request.Action = (int)command.Action;
            request.Id = command.Id;
            request.Option = command.Option;
            request.Currency = command.Currency;
            request.Cost = command.Cost;
            request.Draws = command.Draws;

            using var response = await CallAsync<G2C_CapybaraAdventure>(senderRef, request);
            return new AdventureReply(response.Error, response.Message, response.Revision, response.GameDayTicks,
                response.StateJson, response.ResultJson);
        }

        /// <summary>通过当前客户端会话发起 RPC。</summary>
        /// <param name="senderRef">异步等待后用于重新获取发送组件的实体引用。</param>
        /// <param name="request">本次处理的请求。</param>
        private static async ETTask<T> CallAsync<T>(EntityRef<ClientSenderComponent> senderRef, IRequest request)
            where T : MessageObject, IResponse
        {
            ClientSenderComponent sender = senderRef;
            if (sender == null) throw new RpcException(ErrorCore.ERR_Cancel, "登录会话已关闭。");
            var response = await sender.Call(request, false) as T;
            if ((ClientSenderComponent)senderRef == null)
            {
                response?.Dispose();
                throw new RpcException(ErrorCore.ERR_Cancel, "登录会话已关闭。");
            }
            return response ?? throw new InvalidOperationException("Unexpected adventure response.");
        }
    }
}
