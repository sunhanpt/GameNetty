using System.Threading;
using MongoDB.Driver;

namespace ET.Server
{
    /// <summary>按玩家 ID 存取冒险快照，用版本条件协调同一玩家的并发写入。</summary>
    [FriendOf(typeof(DBComponent))]
    internal static class CapybaraProgressStore
    {
        /// <summary>按玩家标识异步读取冒险存档。</summary>
        /// <param name="db">当前区服使用的数据库组件。</param>
        /// <param name="playerId">存档所属玩家标识。</param>
        /// <param name="cancellation">控制异步操作取消的信号。</param>
        public static async ETTask<CapybaraProgress> ReadAsync(DBComponent db, long playerId, CancellationToken cancellation)
        {
            return await GetCollection(db).Find(ByPlayer(playerId)).FirstOrDefaultAsync(cancellation);
        }

        /// <summary>仅在数据库中的版本符合预期时替换快照；首次建档允许插入，竞争失败返回 false 交由调用方重读。</summary>
        /// <param name="db">当前区服使用的数据库组件。</param>
        /// <param name="expectedRevision">客户端发起修改时所依据的存档修订号。</param>
        /// <param name="progress">当前进度或对应的进度记录。</param>
        /// <param name="cancellation">控制异步操作取消的信号。</param>
        public static async ETTask<bool> TrySaveAsync(DBComponent db, long expectedRevision, CapybaraProgress progress,
            CancellationToken cancellation)
        {
            var revision = ByPlayer(progress.PlayerId) & Builders<CapybaraProgress>.Filter.Eq(row => row.Revision, expectedRevision);
            try
            {
                var write = await GetCollection(db).ReplaceOneAsync(revision, progress,
                    new ReplaceOptions { IsUpsert = expectedRevision == 0 }, cancellation);
                return write.MatchedCount == 1 || write.UpsertedId != null;
            }
            catch (MongoWriteException error) when (error.WriteError?.Category == ServerErrorCategory.DuplicateKey)
            {
                return false;
            }
        }

        /// <summary>构造按玩家标识匹配存档的查询条件。</summary>
        /// <param name="playerId">存档所属玩家标识。</param>
        private static FilterDefinition<CapybaraProgress> ByPlayer(long playerId) =>
            Builders<CapybaraProgress>.Filter.Eq(row => row.PlayerId, playerId);

        /// <summary>获取保存冒险进度的数据库集合。</summary>
        /// <param name="db">当前区服使用的数据库组件。</param>
        private static IMongoCollection<CapybaraProgress> GetCollection(DBComponent db) =>
            db.database.GetCollection<CapybaraProgress>("CapybaraProgress")
                .WithWriteConcern(WriteConcern.WMajority.With(journal: true));
    }
}
