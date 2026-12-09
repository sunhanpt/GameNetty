using System;
using System.Threading;
using CapybaraRebuild;
using MongoDB.Driver;

namespace ET.Server
{
    /// <summary>响应登录后的营地首页摘要查询。</summary>
    [MessageSessionHandler(SceneType.Gate)]
    public sealed class C2G_CampOverviewHandler : MessageSessionHandler<C2G_CampOverview, G2C_CampOverview>
    {
        /// <summary>在 Gate 读取角色存档并填充本次营地查询的响应。</summary>
        /// <param name="session">本次操作关联的会话。</param>
        /// <param name="request">本次处理的请求。</param>
        /// <param name="response">需要填充的协议响应。</param>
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

    /// <summary>响应营地完整档案查询，供首页之外的功能读取。</summary>
    [MessageSessionHandler(SceneType.Gate)]
    public sealed class C2G_CampProfileHandler : MessageSessionHandler<C2G_CampProfile, G2C_CampProfile>
    {
        /// <summary>在 Gate 读取角色存档并填充本次营地查询的响应。</summary>
        /// <param name="session">本次操作关联的会话。</param>
        /// <param name="request">本次处理的请求。</param>
        /// <param name="response">需要填充的协议响应。</param>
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
        /// <summary>按当前登录会话读取玩家的营地进度。</summary>
        /// <param name="session">本次操作关联的会话。</param>
        /// <param name="version">客户端登录时读取的冒险配表版本，须与服务端 AdventureCatalog.Version 一致。</param>
        /// <param name="response">校验或读档失败时，用于返回错误码和原因。</param>
        /// <returns>营地玩法实例、存档修订号、游戏日和原旅程阶段；失败时返回默认元组。</returns>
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
