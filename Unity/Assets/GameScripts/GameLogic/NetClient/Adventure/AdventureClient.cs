using System;
using System.Threading.Tasks;
using CapybaraRebuild;

namespace ET
{
    /// <summary>封装营地查询及冒险修改命令的客户端 RPC。</summary>
    public static class AdventureClient
    {
        /// <summary>登录后独立读取营地摘要，把后续资料查询和命令发送绑定到同一会话。</summary>
        /// <param name="senderRef">本次登录的发送组件，跨等待后须重新验证。</param>
        /// <param name="report">可选的规则配置加载进度回调。</param>
        public static async Task<AdventureSession> LoadProgressAsync(EntityRef<ClientSenderComponent> senderRef, Action<string> report)
        {
            var catalog = AdventureCatalog.Load();
            CampSummary summary;
            long revision;
            using (var request = C2G_CampOverview.Create())
            {
                request.CatalogVersion = catalog.Version;
                using var response = await CallAsync<G2C_CampOverview>(senderRef, request);
                if (response.Error != 0) throw new RpcException(response.Error, response.Message);
                summary = new CampSummary(response.View ?? throw new InvalidOperationException("Missing camp overview."));
                revision = response.Revision;
            }
            ClientSenderComponent sender = senderRef;
            if (sender == null) throw new RpcException(ErrorCore.ERR_Cancel, "登录会话已关闭。");
            var session = sender.AddComponent<AdventureSession>();
            EntityRef<AdventureSession> owner = session;
            await session.InitializeAsync(catalog, summary, revision, () => ReadCampProfileAsync(senderRef, catalog.Version),
                (command, expected, id) => SendAsync(senderRef, catalog.Version, command, expected, id), report);
            return (AdventureSession)owner ?? throw new RpcException(ErrorCore.ERR_Cancel, "登录会话已关闭。");
        }

        /// <summary>请求营地的详细养成存档。</summary>
        /// <param name="sender">当前会话的消息发送组件。</param>
        /// <param name="catalogVersion">客户端所用的玩法配置版本。</param>
        private static async Task<(Profile Profile, long Revision, long Day, Phase Resume)> ReadCampProfileAsync(
            EntityRef<ClientSenderComponent> sender, string catalogVersion)
        {
            using var request = C2G_CampProfile.Create();
            request.CatalogVersion = catalogVersion;
            using var response = await CallAsync<G2C_CampProfile>(sender, request);
            if (response.Error != 0) throw new RpcException(response.Error, response.Message);
            var profile = AdventureCatalog.Read<Profile>(response.ProfileJson) ?? throw new InvalidOperationException("Missing camp profile.");
            return (profile, response.Revision, response.GameDayTicks, (Phase)response.ResumePhase);
        }

        /// <summary>发送冒险命令并等待服务端回包。</summary>
        /// <param name="senderRef">异步等待后用于重新获取发送组件的实体引用。</param>
        /// <param name="catalogVersion">客户端所用的玩法配置版本。</param>
        /// <param name="command">一次冒险玩法命令及其输入。</param>
        /// <param name="revision">当前操作关联的存档修订号。</param>
        /// <param name="commandId">用于识别同一次修改操作的命令标识。</param>
        private static async Task<AdventureReply> SendAsync(EntityRef<ClientSenderComponent> senderRef, string catalogVersion,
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
