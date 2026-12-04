using MongoDB.Bson.Serialization.Attributes;

namespace ET.Server
{
    [EnableClass]
    public sealed class PlayerIdentity
    {
        [BsonId]
        public string Account { get; set; }
        public long PlayerId { get; set; }
    }
}
