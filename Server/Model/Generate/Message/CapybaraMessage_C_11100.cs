using MemoryPack;
using System.Collections.Generic;

namespace ET
{
    [MemoryPackable]
    [Message(CapybaraMessage.C2G_CapybaraAdventure)]
    [ResponseType(nameof(G2C_CapybaraAdventure))]
    public partial class C2G_CapybaraAdventure : MessageObject, ISessionRequest
    {
        public static C2G_CapybaraAdventure Create(bool isFromPool = false)
        {
            return ObjectPool.Instance.Fetch(typeof(C2G_CapybaraAdventure), isFromPool) as C2G_CapybaraAdventure;
        }

        [MemoryPackOrder(0)]
        public int RpcId { get; set; }

        [MemoryPackOrder(1)]
        public string CatalogVersion { get; set; }

        [MemoryPackOrder(2)]
        public string CommandId { get; set; }

        [MemoryPackOrder(3)]
        public long ExpectedRevision { get; set; }

        [MemoryPackOrder(4)]
        public int Action { get; set; }

        [MemoryPackOrder(5)]
        public int Id { get; set; }

        [MemoryPackOrder(6)]
        public int Option { get; set; }

        [MemoryPackOrder(7)]
        public int Currency { get; set; }

        [MemoryPackOrder(8)]
        public int Cost { get; set; }

        [MemoryPackOrder(9)]
        public int Draws { get; set; }

        public override void Dispose()
        {
            if (!this.IsFromPool)
            {
                return;
            }

            this.RpcId = default;
            this.CatalogVersion = default;
            this.CommandId = default;
            this.ExpectedRevision = default;
            this.Action = default;
            this.Id = default;
            this.Option = default;
            this.Currency = default;
            this.Cost = default;
            this.Draws = default;

            ObjectPool.Instance.Recycle(this);
        }
    }

    [MemoryPackable]
    [Message(CapybaraMessage.G2C_CapybaraAdventure)]
    public partial class G2C_CapybaraAdventure : MessageObject, ISessionResponse
    {
        public static G2C_CapybaraAdventure Create(bool isFromPool = false)
        {
            return ObjectPool.Instance.Fetch(typeof(G2C_CapybaraAdventure), isFromPool) as G2C_CapybaraAdventure;
        }

        [MemoryPackOrder(0)]
        public int RpcId { get; set; }

        [MemoryPackOrder(1)]
        public int Error { get; set; }

        [MemoryPackOrder(2)]
        public string Message { get; set; }

        [MemoryPackOrder(3)]
        public long Revision { get; set; }

        [MemoryPackOrder(4)]
        public long GameDayTicks { get; set; }

        [MemoryPackOrder(5)]
        public string StateJson { get; set; }

        [MemoryPackOrder(6)]
        public string ResultJson { get; set; }

        public override void Dispose()
        {
            if (!this.IsFromPool)
            {
                return;
            }

            this.RpcId = default;
            this.Error = default;
            this.Message = default;
            this.Revision = default;
            this.GameDayTicks = default;
            this.StateJson = default;
            this.ResultJson = default;

            ObjectPool.Instance.Recycle(this);
        }
    }

    [MemoryPackable]
    [Message(CapybaraMessage.C2G_CampOverview)]
    [ResponseType(nameof(G2C_CampOverview))]
    public partial class C2G_CampOverview : MessageObject, ISessionRequest
    {
        public static C2G_CampOverview Create(bool isFromPool = false)
        {
            return ObjectPool.Instance.Fetch(typeof(C2G_CampOverview), isFromPool) as C2G_CampOverview;
        }

        [MemoryPackOrder(0)]
        public int RpcId { get; set; }

        [MemoryPackOrder(1)]
        public string CatalogVersion { get; set; }

        public override void Dispose()
        {
            if (!this.IsFromPool)
            {
                return;
            }

            this.RpcId = default;
            this.CatalogVersion = default;

            ObjectPool.Instance.Recycle(this);
        }
    }

    [MemoryPackable]
    [Message(CapybaraMessage.G2C_CampOverview)]
    public partial class G2C_CampOverview : MessageObject, ISessionResponse
    {
        public static G2C_CampOverview Create(bool isFromPool = false)
        {
            return ObjectPool.Instance.Fetch(typeof(G2C_CampOverview), isFromPool) as G2C_CampOverview;
        }

        [MemoryPackOrder(0)]
        public int RpcId { get; set; }

        [MemoryPackOrder(1)]
        public int Error { get; set; }

        [MemoryPackOrder(2)]
        public string Message { get; set; }

        [MemoryPackOrder(3)]
        public long Revision { get; set; }

        [MemoryPackOrder(4)]
        public CampOverviewData View { get; set; }

        public override void Dispose()
        {
            if (!this.IsFromPool)
            {
                return;
            }

            this.RpcId = default;
            this.Error = default;
            this.Message = default;
            this.Revision = default;
            this.View = default;

            ObjectPool.Instance.Recycle(this);
        }
    }

    [MemoryPackable]
    [Message(CapybaraMessage.CampOverviewData)]
    public partial class CampOverviewData : MessageObject
    {
        public static CampOverviewData Create(bool isFromPool = false)
        {
            return ObjectPool.Instance.Fetch(typeof(CampOverviewData), isFromPool) as CampOverviewData;
        }

        [MemoryPackOrder(0)]
        public int ChapterId { get; set; }

        [MemoryPackOrder(1)]
        public int BestStage { get; set; }

        [MemoryPackOrder(2)]
        public bool Cleared { get; set; }

        [MemoryPackOrder(3)]
        public int PetId { get; set; }

        [MemoryPackOrder(4)]
        public int Stamina { get; set; }

        [MemoryPackOrder(5)]
        public int Gems { get; set; }

        [MemoryPackOrder(6)]
        public int Gold { get; set; }

        [MemoryPackOrder(7)]
        public string Rank { get; set; }

        [MemoryPackOrder(8)]
        public long Power { get; set; }

        [MemoryPackOrder(9)]
        public int LockedTabs { get; set; }

        [MemoryPackOrder(10)]
        public int BadgeTabs { get; set; }

        [MemoryPackOrder(11)]
        public int ResumePhase { get; set; }

        public override void Dispose()
        {
            if (!this.IsFromPool)
            {
                return;
            }

            this.ChapterId = default;
            this.BestStage = default;
            this.Cleared = default;
            this.PetId = default;
            this.Stamina = default;
            this.Gems = default;
            this.Gold = default;
            this.Rank = default;
            this.Power = default;
            this.LockedTabs = default;
            this.BadgeTabs = default;
            this.ResumePhase = default;

            ObjectPool.Instance.Recycle(this);
        }
    }

    [MemoryPackable]
    [Message(CapybaraMessage.C2G_CampProfile)]
    [ResponseType(nameof(G2C_CampProfile))]
    public partial class C2G_CampProfile : MessageObject, ISessionRequest
    {
        public static C2G_CampProfile Create(bool isFromPool = false)
        {
            return ObjectPool.Instance.Fetch(typeof(C2G_CampProfile), isFromPool) as C2G_CampProfile;
        }

        [MemoryPackOrder(0)]
        public int RpcId { get; set; }

        [MemoryPackOrder(1)]
        public string CatalogVersion { get; set; }

        public override void Dispose()
        {
            if (!this.IsFromPool)
            {
                return;
            }

            this.RpcId = default;
            this.CatalogVersion = default;

            ObjectPool.Instance.Recycle(this);
        }
    }

    [MemoryPackable]
    [Message(CapybaraMessage.G2C_CampProfile)]
    public partial class G2C_CampProfile : MessageObject, ISessionResponse
    {
        public static G2C_CampProfile Create(bool isFromPool = false)
        {
            return ObjectPool.Instance.Fetch(typeof(G2C_CampProfile), isFromPool) as G2C_CampProfile;
        }

        [MemoryPackOrder(0)]
        public int RpcId { get; set; }

        [MemoryPackOrder(1)]
        public int Error { get; set; }

        [MemoryPackOrder(2)]
        public string Message { get; set; }

        [MemoryPackOrder(3)]
        public long Revision { get; set; }

        [MemoryPackOrder(4)]
        public long GameDayTicks { get; set; }

        [MemoryPackOrder(5)]
        public int ResumePhase { get; set; }

        [MemoryPackOrder(6)]
        public string ProfileJson { get; set; }

        public override void Dispose()
        {
            if (!this.IsFromPool)
            {
                return;
            }

            this.RpcId = default;
            this.Error = default;
            this.Message = default;
            this.Revision = default;
            this.GameDayTicks = default;
            this.ResumePhase = default;
            this.ProfileJson = default;

            ObjectPool.Instance.Recycle(this);
        }
    }

    public static class CapybaraMessage
    {
        public const ushort C2G_CapybaraAdventure = 11101;
        public const ushort G2C_CapybaraAdventure = 11102;
        public const ushort C2G_CampOverview = 11103;
        public const ushort G2C_CampOverview = 11104;
        public const ushort CampOverviewData = 11105;
        public const ushort C2G_CampProfile = 11106;
        public const ushort G2C_CampProfile = 11107;
    }
}