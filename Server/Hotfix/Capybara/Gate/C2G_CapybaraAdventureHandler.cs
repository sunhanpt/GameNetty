using System;
using System.Security.Cryptography;
using System.Threading;
using CapybaraRebuild;
using MongoDB.Driver;

namespace ET.Server
{
    /// <summary>Gate 的冒险命令入口。校验登录会话与配置版本，执行玩法命令并返回已持久化的结果。</summary>
    [MessageSessionHandler(SceneType.Gate)]
    public sealed class C2G_CapybaraAdventureHandler : MessageSessionHandler<C2G_CapybaraAdventure, G2C_CapybaraAdventure>
    {
        /// <summary>当前玩法状态拒绝该操作时返回的错误码。</summary>
        private const int ActionRejected = 210101;
        /// <summary>无法读取或写入存档时的错误码。</summary>
        private const int StorageUnavailable = 210102;
        /// <summary>客户端与服务端配置版本不匹配时的错误码。</summary>
        private const int CatalogMismatch = 210103;
        /// <summary>客户端预期的修订号已过期时的错误码。</summary>
        private const int RevisionConflict = 210104;

        /// <summary>快照查询直接返回当前进度；修改命令还需核对重试标识和版本，成功写入后才能确认。</summary>
        /// <param name="session">本次操作关联的会话。</param>
        /// <param name="request">本次处理的请求。</param>
        /// <param name="response">需要填充的协议响应。</param>
        protected override async ETTask Run(Session session, C2G_CapybaraAdventure request, G2C_CapybaraAdventure response)
        {
            Player player = session.GetComponent<SessionPlayerComponent>()?.Player;
            if (!ValidateSession(session, player, response))
            {
                return;
            }
            EntityRef<Session> sessionRef = session;
            EntityRef<Player> playerRef = player;

            AdventureCatalog catalog = AdventureCatalog.Server;
            if (!string.Equals(request.CatalogVersion, catalog.Version, StringComparison.Ordinal))
            {
                Reject(response, CatalogMismatch, "冒险配置已更新，请更新客户端后登录。");
                return;
            }

            long playerId = player.Id;
            DateTime gameDay = Adventure.GameDayAt(TimeInfo.Instance.ClientNow());
            response.GameDayTicks = gameDay.Ticks;
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                DBComponent db = session.Root().GetComponent<DBManagerComponent>().GetZoneDB(session.Zone());
                EntityRef<DBComponent> dbRef = db;
                CapybaraProgress progress = await CapybaraProgressStore.ReadAsync(db, playerId, timeout.Token);
                if (!ValidateSession(sessionRef, playerRef, response))
                {
                    return;
                }

                if (progress == null)
                {
                    var initial = new Adventure(catalog.Data, null, null, () => gameDay);
                    progress = new CapybaraProgress { PlayerId = playerId, StateJson = AdventureCatalog.Write(initial.Save) };
                }
                WriteSnapshot(response, progress);

                if (request.Action == (int)JourneyAction.Snapshot) return;
                if (!Guid.TryParseExact(request.CommandId, "N", out Guid commandId) || commandId == Guid.Empty)
                {
                    Reject(response, ActionRejected, "冒险操作编号无效。");
                    return;
                }
                string operationId = commandId.ToString("N");
                string replayKey = CapybaraProgress.ReplayKey(request, operationId);
                // 先检查重放，再检查版本冲突。上次提交成功而回包丢失时，客户端仍携带提交前的版本。
                if (progress.IsReplay(request.ExpectedRevision, operationId, replayKey))
                {
                    response.ResultJson = progress.LastResultJson;
                    return;
                }
                if (request.ExpectedRevision != progress.Revision)
                {
                    Reject(response, RevisionConflict, "冒险进度已同步，请确认后重新操作。");
                    return;
                }

                CapybaraProgress next = ExecuteCommand(catalog, progress, request, replayKey, gameDay);
                if (next == null)
                {
                    Reject(response, ActionRejected, "当前进度无法执行该操作。");
                    return;
                }

                bool committed = await CapybaraProgressStore.TrySaveAsync(GetDatabase(dbRef), progress.Revision, next, timeout.Token);
                if (!ValidateSession(sessionRef, playerRef, response)) return;

                // 条件写未命中时重读数据库。相同操作已经提交则返回它的结果，其他操作抢先提交则报告版本冲突。
                if (!committed)
                {
                    next = await CapybaraProgressStore.ReadAsync(GetDatabase(dbRef), playerId, timeout.Token);
                    if (!ValidateSession(sessionRef, playerRef, response)) return;
                    if (next == null)
                    {
                        RejectStorageUnavailable(response);
                        return;
                    }
                    if (!next.IsReplay(request.ExpectedRevision, operationId, replayKey))
                        Reject(response, RevisionConflict, "冒险进度已同步，请确认后重新操作。");
                }
                WriteSnapshot(response, next);
                if (response.Error == 0) response.ResultJson = next.LastResultJson;
            }
            catch (Exception error) when (error is MongoException or TimeoutException or OperationCanceledException)
            {
                Log.Error($"capybara storage unavailable for player={playerId}: {error.GetType().Name}");
                RejectStorageUnavailable(response);
            }
        }

        /// <summary>从当前快照计算待写入的新快照和回放结果；玩法拒绝命令时返回 null。</summary>
        /// <param name="catalog">与当前会话版本匹配的配置目录。</param>
        /// <param name="progress">当前进度或对应的进度记录。</param>
        /// <param name="request">本次处理的请求。</param>
        /// <param name="replayKey">判断命令重试时使用的幂等键。</param>
        /// <param name="gameDay">服务端采用的游戏日。</param>
        private static CapybaraProgress ExecuteCommand(AdventureCatalog catalog, CapybaraProgress progress,
            C2G_CapybaraAdventure request, string replayKey, DateTime gameDay)
        {
            Save save = AdventureCatalog.Read<Save>(progress.StateJson);
            if (save?.profile == null || save.version != 1)
                throw new InvalidOperationException($"Invalid Capybara save for player {progress.PlayerId}");

            var game = new Adventure(catalog.Data, save, null, () => gameDay);
            var command = new AdventureCommand((JourneyAction)request.Action, request.Id, request.Option,
                request.Currency, request.Cost, request.Draws);
            AdventureResult result = game.Execute(command, RandomNumberGenerator.GetInt32(int.MaxValue));
            if (result == null) return null;

            return new CapybaraProgress
            {
                PlayerId = progress.PlayerId,
                Revision = progress.Revision + 1,
                StateJson = AdventureCatalog.Write(game.Save),
                LastCommandId = replayKey,
                LastResultJson = AdventureCatalog.Write(result)
            };
        }

        /// <summary>检查当前会话是否关联可操作的玩家。</summary>
        /// <param name="session">本次操作关联的会话。</param>
        /// <param name="player">当前会话关联的 ET 玩家实体。</param>
        /// <param name="response">需要填充的协议响应。</param>
        internal static bool ValidateSession(Session session, Player player, IResponse response)
        {
            if (session != null && !session.IsDisposed && player != null && !player.IsDisposed &&
                player.GetComponent<PlayerSessionComponent>()?.Session == session)
            {
                return true;
            }

            if (response is G2C_CapybaraAdventure snapshot) snapshot.StateJson = null;
            response.Error = ErrorCore.ERR_UnverifiedSessionSendMessage;
            response.Message = "登录会话已失效，请重新登录。";
            return false;
        }

        /// <summary>获取当前区服的存档数据库。</summary>
        /// <param name="dbRef">跨异步边界持有的数据库实体引用。</param>
        private static DBComponent GetDatabase(EntityRef<DBComponent> dbRef)
        {
            DBComponent db = dbRef;
            return db ?? throw new OperationCanceledException("The adventure database component has been disposed.");
        }

        /// <summary>返回存储服务暂不可用的错误。</summary>
        /// <param name="response">需要填充的协议响应。</param>
        private static void RejectStorageUnavailable(G2C_CapybaraAdventure response)
        {
            response.StateJson = null;
            Reject(response, StorageUnavailable, "暂时无法读取或保存进度，请重试。");
        }

        /// <summary>将服务端存档与修订号写入响应。</summary>
        /// <param name="response">需要填充的协议响应。</param>
        /// <param name="progress">当前进度或对应的进度记录。</param>
        private static void WriteSnapshot(G2C_CapybaraAdventure response, CapybaraProgress progress)
        {
            response.Revision = progress.Revision;
            response.StateJson = progress.StateJson;
        }

        /// <summary>填充命令拒绝响应及其错误原因。</summary>
        /// <param name="response">需要填充的协议响应。</param>
        /// <param name="code">协议返回的业务错误码。</param>
        /// <param name="message">要显示或返回的消息。</param>
        private static void Reject(G2C_CapybaraAdventure response, int code, string message)
        {
            response.Error = code;
            response.Message = message;
        }
    }
}
