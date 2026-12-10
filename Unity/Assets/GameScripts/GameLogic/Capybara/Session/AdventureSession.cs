using System;
using System.Threading.Tasks;
using CapybaraRebuild;

namespace ET
{
    /// <summary>登录发送组件持有的冒险数据，在主 Fiber 上提交进度，退出登录后随父组件释放。</summary>
    [ComponentOf]
    public sealed class AdventureSession : Entity, IAwake
    {
        /// <summary>最近一次通过校验的服务端进度。</summary>
        internal AdventureSnapshot Saved;
        /// <summary>当前登录使用的 Luban 配置目录。</summary>
        internal AdventureCatalog Catalog;
        /// <summary>读取完整营地资料的会话请求。</summary>
        internal Func<Task<(Profile Profile, long Revision, long Day, Phase Resume)>> ReadProfile;
        /// <summary>发送冒险命令，参数依次为命令、预期修订号和重试沿用的 ID。</summary>
        internal Func<AdventureCommand, long, string, Task<AdventureReply>> Send;
        /// <summary>尚未确认的写操作，保留原始参数、修订号和幂等 ID。</summary>
        internal (AdventureCommand Command, long Revision, string Id)? Pending;
        /// <summary>从请求开始到提交结束独占本会话。</summary>
        internal bool InFlight;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>GM 选关的临时进度，退出测试后丢弃。</summary>
        internal AdventureSnapshot Preview;
#endif
        /// <summary>供表现订阅读取的状态，开发模式优先显示临时进度。</summary>
        internal AdventureSnapshot Current
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (Preview != null) return Preview;
#endif
                return Saved;
            }
        }
    }

    /// <summary>同一次响应的冒险模型、首屏摘要、可恢复阶段和存档修订号。</summary>
    internal sealed class AdventureSnapshot
    {
        /// <summary>从该版本存档恢复的读取模型。</summary>
        internal readonly Adventure Game;
        /// <summary>首次进入营地的精简资料，读取完整资料后为空。</summary>
        internal readonly CampSummary Overview;
        /// <summary>营地可继续的旅程阶段，Camp 表示没有待恢复旅程。</summary>
        internal readonly Phase Resume;
        /// <summary>Gate 分配的存档修订号。</summary>
        internal readonly long Revision;

        /// <summary>将同一响应的数据组合为可发布的状态。</summary>
        /// <param name="game">该响应对应的冒险模型。</param>
        /// <param name="revision">服务端修订号。</param>
        /// <param name="resume">营地入口对应的旅程阶段。</param>
        /// <param name="overview">可选的首屏摘要。</param>
        internal AdventureSnapshot(Adventure game, long revision, Phase resume = Phase.Camp, CampSummary overview = null)
        {
            Game = game;
            Revision = revision;
            Resume = resume;
            Overview = overview;
        }
    }

    /// <summary>网络适配器在 RPC 响应释放前复制的营地首屏字段。</summary>
    public sealed class CampSummary
    {
        /// <summary>选中的章节业务 ID。</summary>
        internal readonly int ChapterId;
        /// <summary>章节最高生存天数。</summary>
        internal readonly int BestStage;
        /// <summary>章节是否已通关。</summary>
        internal readonly bool Cleared;
        /// <summary>宠物业务 ID。</summary>
        internal readonly int PetId;
        /// <summary>当前体力。</summary>
        internal readonly int Stamina;
        /// <summary>当前宝石。</summary>
        internal readonly int Gems;
        /// <summary>当前金币。</summary>
        internal readonly int Gold;
        /// <summary>角色段位。</summary>
        internal readonly string Rank;
        /// <summary>角色战力。</summary>
        internal readonly long Power;
        /// <summary>按页签编号编码的锁定位。</summary>
        internal readonly int LockedTabs;
        /// <summary>按页签编号编码的提醒位。</summary>
        internal readonly int BadgeTabs;
        /// <summary>上次离开旅程时的阶段。</summary>
        internal readonly Phase Resume;

        /// <summary>复制登录后首次获取的营地摘要。</summary>
        /// <param name="view">仅在 RPC 范围内使用的协议对象。</param>
        public CampSummary(CampOverviewData view)
        {
            ChapterId = view.ChapterId;
            BestStage = view.BestStage;
            Cleared = view.Cleared;
            PetId = view.PetId;
            Stamina = view.Stamina;
            Gems = view.Gems;
            Gold = view.Gold;
            Rank = view.Rank;
            Power = view.Power;
            LockedTabs = view.LockedTabs;
            BadgeTabs = view.BadgeTabs;
            Resume = (Phase)view.ResumePhase;
        }
    }

    /// <summary>提交来源，决定表现层此次应更新资料、切换旅程或延后至命令演出。</summary>
    internal enum AdventureChange { Overview, Profile, Restore, Command, Preview }

    /// <summary>主场景的进度提交通知，订阅者按登录会话读取最新状态。</summary>
    internal struct AdventureStateChanged
    {
        /// <summary>产生变更的会话，退出后引用失效。</summary>
        internal EntityRef<AdventureSession> Session;
        /// <summary>本次提交对应的业务来源。</summary>
        internal AdventureChange Kind;
    }
}
