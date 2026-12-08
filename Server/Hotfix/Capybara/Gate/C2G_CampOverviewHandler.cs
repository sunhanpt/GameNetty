using System;
using System.Threading;
using CapybaraRebuild;
using MongoDB.Driver;

namespace ET.Server
{
    [MessageSessionHandler(SceneType.Gate)]
    public sealed class C2G_CampOverviewHandler : MessageSessionHandler<C2G_CampOverview, G2C_CampOverview>
    {
        protected override async ETTask Run(Session session, C2G_CampOverview request, G2C_CampOverview response)
        {
            var (camp, revision, _, resume) = await CampProgressReader.Read(session, request.CatalogVersion, response);
            if (camp == null) return;
            int locks = 0, badges = 0;
            foreach (var page in Enum.GetValues<CampPage>())
            {
                if (camp.CampTabLocked(page)) locks |= 1 << (int)page;
                else if (camp.CampTabBadge(page)) badges |= 1 << (int)page;
            }
            response.Revision = revision;
            var view = CampOverviewData.Create();
            view.ChapterId = camp.CampChapterId;
            view.BestStage = camp.CampBestStage;
            view.Cleared = camp.Profile.cleared.Contains(view.ChapterId);
            view.PetId = camp.Profile.petId;
            view.Stamina = camp.Profile.stamina;
            view.Gems = camp.ItemCount(2);
            view.Gold = camp.Profile.gold;
            view.Rank = camp.HudRank;
            view.Power = camp.HudPower;
            view.LockedTabs = locks;
            view.BadgeTabs = badges;
            view.ResumePhase = (int)resume;
            response.View = view;
        }
    }

    [MessageSessionHandler(SceneType.Gate)]
    public sealed class C2G_CampProfileHandler : MessageSessionHandler<C2G_CampProfile, G2C_CampProfile>
    {
        protected override async ETTask Run(Session session, C2G_CampProfile request, G2C_CampProfile response)
        {
            var (camp, revision, day, resume) = await CampProgressReader.Read(session, request.CatalogVersion, response);
            if (camp == null) return;
            response.ProfileJson = AdventureCatalog.Write(camp.Profile);
            response.Revision = revision;
            response.GameDayTicks = day.Ticks;
            response.ResumePhase = (int)resume;
        }
    }

    /// <summary>为营地摘要和完整角色资料共用一次读档流程，保留可恢复的阶段，并用永久角色数据计算营地数值。</summary>
    internal static class CampProgressReader
    {
        internal static async ETTask<(Adventure, long, DateTime, Phase)> Read(Session session, string version, IResponse response)
        {
            Player player = session.GetComponent<SessionPlayerComponent>()?.Player;
            if (!C2G_CapybaraAdventureHandler.ValidateSession(session, player, response)) return default;
            var catalog = AdventureCatalog.Server;
            if (!string.Equals(version, catalog.Version, StringComparison.Ordinal))
            {
                response.Error = 210103;
                response.Message = "冒险配置已更新，请更新客户端后登录。";
                return default;
            }
            EntityRef<Session> sessionRef = session;
            EntityRef<Player> playerRef = player;
            long playerId = player.Id;
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var db = session.Root().GetComponent<DBManagerComponent>().GetZoneDB(session.Zone());
                var progress = await CapybaraProgressStore.ReadAsync(db, playerId, timeout.Token);
                if (!C2G_CapybaraAdventureHandler.ValidateSession(sessionRef, playerRef, response)) return default;
                var day = Adventure.GameDayAt(TimeInfo.Instance.ClientNow());
                Save save = progress == null ? new Save() : AdventureCatalog.Read<Save>(progress.StateJson);
                if (save?.version != 1 || save.profile == null) throw new InvalidOperationException("Invalid adventure save.");
                var game = new Adventure(catalog.Data, save, null, () => day);
                Phase resume = game.Phase;
                // This save belongs to this read. The camp uses permanent player stats, even during a run.
                save.run = null;
                return (game, progress?.Revision ?? 0, day, resume);
            }
            catch (Exception error) when (error is MongoException or TimeoutException or OperationCanceledException)
            {
                Log.Error($"camp storage unavailable for player={playerId}: {error.GetType().Name}");
                response.Error = 210102;
                response.Message = "暂时无法读取营地，请重试。";
                return default;
            }
        }
    }
}
