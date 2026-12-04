using System;
using System.Threading;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ET.Server
{
    [FriendOf(typeof(DBComponent))]
    public static class PlayerIdentityStore
    {
        public static async ETTask<long> GetOrCreate(DBComponent db, string account)
        {
            using CancellationTokenSource timeout = new(5000);
            var identities = db.database.GetCollection<PlayerIdentity>("PlayerIdentity")
                .WithWriteConcern(WriteConcern.WMajority.With(journal: true));
            var filter = Builders<PlayerIdentity>.Filter.Eq(identity => identity.Account, account);
            PlayerIdentity current = await identities.Find(filter).FirstOrDefaultAsync(timeout.Token);
            if (current != null) return current.PlayerId;

            // Existing main-game saves use the player ID first assigned by the former demo.
            const string playerIdField = nameof(PlayerIdentity.PlayerId);
            var legacyFilter = Builders<BsonDocument>.Filter.Eq("_id", account);
            var projection = Builders<BsonDocument>.Projection.Include(playerIdField);
            var legacy = await db.database.GetCollection<BsonDocument>("AdventureProgress")
                .Find(legacyFilter).Project(projection).FirstOrDefaultAsync(timeout.Token);
            long playerId = legacy == null ? IdGenerater.Instance.GenerateId() : legacy[playerIdField].AsInt64;
            if (playerId <= 0) throw new InvalidOperationException("Invalid stored player ID.");

            var update = Builders<PlayerIdentity>.Update.SetOnInsert(identity => identity.PlayerId, playerId);
            var options = new FindOneAndUpdateOptions<PlayerIdentity> { IsUpsert = true, ReturnDocument = ReturnDocument.After };
            PlayerIdentity stored = await identities.FindOneAndUpdateAsync(filter, update, options, timeout.Token);
            return stored.PlayerId;
        }
    }
}
