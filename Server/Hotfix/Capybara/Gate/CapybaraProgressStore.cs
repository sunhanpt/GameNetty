using System.Threading;
using MongoDB.Driver;

namespace ET.Server
{
    /// <summary>按玩家 ID 存取冒险快照，用版本条件协调同一玩家的并发写入。</summary>
    [FriendOf(typeof(DBComponent))]
    internal static class CapybaraProgressStore
    {
        public static async ETTask<CapybaraProgress> ReadAsync(DBComponent db, long playerId, CancellationToken cancellation)
        {
            return await GetCollection(db).Find(ByPlayer(playerId)).FirstOrDefaultAsync(cancellation);
        }

        /// <summary>仅在数据库中的版本符合预期时替换快照；首次建档允许插入，竞争失败返回 false 交由调用方重读。</summary>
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

        private static FilterDefinition<CapybaraProgress> ByPlayer(long playerId) =>
            Builders<CapybaraProgress>.Filter.Eq(row => row.PlayerId, playerId);

        private static IMongoCollection<CapybaraProgress> GetCollection(DBComponent db) =>
            db.database.GetCollection<CapybaraProgress>("CapybaraProgress")
                .WithWriteConcern(WriteConcern.WMajority.With(journal: true));
    }
}
