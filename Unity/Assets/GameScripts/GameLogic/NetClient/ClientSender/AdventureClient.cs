using System;
using System.Threading.Tasks;
using CapybaraRebuild;

namespace ET
{
    public static class AdventureClient
    {
        public static async ETTask<(CampOverviewData View, long Revision)> ReadCampOverviewAsync(EntityRef<ClientSenderComponent> sender, string catalogVersion)
        {
            using var request = C2G_CampOverview.Create();
            request.CatalogVersion = catalogVersion;
            using var response = await CallAsync<G2C_CampOverview>(sender, request);
            if (response.Error != 0) throw new RpcException(response.Error, response.Message);
            return (response.View ?? throw new InvalidOperationException("Missing camp overview."), response.Revision);
        }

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

        public static async Task<AdventureReply> SendForViewAsync(EntityRef<ClientSenderComponent> sender, string catalogVersion,
                AdventureCommand command, long revision, string commandId)
        {
            return await SendAsync(sender, catalogVersion, command, revision, commandId);
        }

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
