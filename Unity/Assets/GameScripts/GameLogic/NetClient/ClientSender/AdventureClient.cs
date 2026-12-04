using System;
using System.Threading.Tasks;
using CapybaraRebuild;

namespace ET
{
    public static class AdventureClient
    {
        public static ETTask<AdventureReply> ReadSnapshotAsync(EntityRef<ClientSenderComponent> sender, string catalogVersion)
        {
            return SendAsync(sender, catalogVersion, new AdventureCommand(JourneyAction.Snapshot), 0, null);
        }

        public static async Task<AdventureReply> SendForViewAsync(EntityRef<ClientSenderComponent> sender, string catalogVersion,
                AdventureCommand command, long revision, string commandId)
        {
            return await SendAsync(sender, catalogVersion, command, revision, commandId);
        }

        private static async ETTask<AdventureReply> SendAsync(EntityRef<ClientSenderComponent> senderRef, string catalogVersion,
                AdventureCommand command, long revision, string commandId)
        {
            ClientSenderComponent sender = senderRef;
            if (sender == null)
                throw new RpcException(ErrorCore.ERR_Cancel, "登录会话已关闭。");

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

            using var response = await sender.Call(request, false) as G2C_CapybaraAdventure;
            if ((ClientSenderComponent)senderRef == null)
                throw new RpcException(ErrorCore.ERR_Cancel, "登录会话已关闭。");
            if (response == null)
                throw new InvalidOperationException("服务器未返回旅程快照。");

            return new AdventureReply(response.Error, response.Message, response.Revision, response.GameDayTicks,
                response.StateJson, response.ResultJson);
        }
    }
}
