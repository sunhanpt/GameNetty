using System;
using System.Collections.Generic;

namespace CapybaraRebuild
{
    /// <summary>表示玩家在营地、旅途交互、战斗或结算中的当前阶段。</summary>
    public enum Phase { Camp, Trail, Event, Skill, Battle, Result }
    /// <summary>记录一次技能选择由哪类事件触发，决定之后的流程。</summary>
    public enum SkillOfferOrigin { Unspecified, Begin, Event, LevelUp }
    /// <summary>旅途日志保存的事件运势分类。</summary>
    public enum JournalFortune { None, Lucky, Great, Unlucky }

    /// <summary>保存跨冒险保留的养成、库存、章节与每日进度。</summary>
    [Serializable]
    public sealed class Profile
    {
        /// <summary>跨局保存的金币、章节进度、体力、装备等级、出战宠物、锻造等级和天赋等级；体力 -1 表示尚未初始化。</summary>
        public int gold, highest = 1, stamina = -1, gearLevel, petId, forgeLevel, talentLevel;
        /// <summary>各项天赋属性已培养的等级。</summary>
        public int[] talentAttributeLevels;
        /// <summary>历史最远天数与营地选择的章节。</summary>
        public int bestDay, campChapter;
        /// <summary>宝箱页曾达到解锁条件。</summary>
        public bool chestTabUnlocked;
        /// <summary>伤害统计入口已解锁。</summary>
        public bool damageStatisticsUnlocked;
        /// <summary>各挑战线路的持久进度。</summary>
        public List<ChallengeProgress> challenges = new List<ChallengeProgress>();
        /// <summary>按章节保存的最高到达天数。</summary>
        public List<ChapterProgress> chapterProgress = new List<ChapterProgress>();
        /// <summary>上次日常领取日期与活跃度所属日期。</summary>
        public string lastDailyClaim, activityDate;
        /// <summary>当前每日挑战奖励进度所属日期。</summary>
        public string dailyRewardDate;
        /// <summary>副本门票消耗统计所属日期。</summary>
        public string dungeonTicketDate;
        /// <summary>今日各类副本门票已使用数量。</summary>
        public List<Reward> dungeonTicketsUsed;
        /// <summary>每日奖励领取进度。</summary>
        public int dailyRewardStage;
        /// <summary>爬塔奖励的领取位置。</summary>
        public int claimedRewardTowerId;
        /// <summary>当日累计活跃点数。</summary>
        public int activityPoints;
        /// <summary>当日已领取的活跃奖励标识。</summary>
        public List<int> activityClaimed = new List<int>();
        /// <summary>当前装备的坐骑和神器标识。</summary>
        public int mountId, artifactId;
        /// <summary>已拥有的藏品标识。</summary>
        public List<int> ownedRelics = new List<int>();
        /// <summary>按装备槽位保存的物品标识。</summary>
        public int[] wornEquipment;
        /// <summary>各装备宝箱的抽取和免费次数记录。</summary>
        public List<EquipmentChestProgress> equipmentChestProgress;
        /// <summary>已通关章节标识。</summary>
        public List<int> cleared = new List<int>();
        /// <summary>背包中的物品与数量。</summary>
        public List<Reward> inventory = new List<Reward>();
    }

    /// <summary>保存进行中冒险的状态，供继续游戏与命令结算使用。</summary>
    [Serializable]
    public sealed class Run
    {
        /// <summary>本局章节、随机种子、当前天数、生命、局内金币、经验、等级、事件、资源、属性和战斗回合。</summary>
        public int chapter, seed, stage, hp, gold, experience, level = 1, eventId, resourceId, stat, round;
        /// <summary>本局里程碑金币、返还体力、遭遇阵容、事件类型、护盾及怒气。</summary>
        public int milestoneGold, refundedStamina, monsterId, eventKind, shield, recharge;
        /// <summary>恢复冒险时应进入的玩法阶段。</summary>
        public Phase phase;
        /// <summary>结算胜负、开局选技、复活、扫荡、重播开场、旧队列和转盘开启标记。</summary>
        public bool won, skillAtStart, revived, sweep, replayOpening, legacyQueue, wheelOpened;
        /// <summary>待处理的旅途事件序列。</summary>
        public int[] eventQueue;
        /// <summary>当前转盘及已确定待结算的奖励标识。</summary>
        public int wheelId, pendingWheelRewardId;
        /// <summary>当前波次、挑战模式、关卡标识与额外开局选项数。</summary>
        public int waveIndex, challengeMode, challengeId, extraStartChoices;
        /// <summary>挑战选项配置、剩余轮次、剩余选择数和选项类型。</summary>
        public int challengeOfferId, offerRoundsLeft, offerPicksLeft, challengeOptionType;
        /// <summary>当前挑战选项中的宝箱是否已打开。</summary>
        public bool challengeBoxOpened;
        /// <summary>离线旅途停靠的天数与事件类型。</summary>
        public int offlineStopDay, offlineStopKind;
        /// <summary>当前选技的触发来源，用于选完后继续对应流程。</summary>
        public SkillOfferOrigin skillOfferOrigin;
        /// <summary>本轮候选技能的刷新计数。</summary>
        public int skillRefreshCount;
        /// <summary>本次每日挑战归属的游戏日期。</summary>
        public string dailyDate;
        /// <summary>本局是否使用每日循环路线。</summary>
        public bool dailyLoop;
        /// <summary>每日路线所在的区段及该段起始位置。</summary>
        public int dailySegment, dailySegmentStart;
        /// <summary>尚待处理的战斗波次。</summary>
        public List<int> pendingWaves = new List<int>();
        /// <summary>本局事件带来的属性修改。</summary>
        public List<string> eventAttributes = new List<string>();
        /// <summary>本局已学习的技能标识。</summary>
        public List<int> skills = new List<int>();
        /// <summary>当前可供玩家选择的候选项。</summary>
        public List<int> choices = new List<int>();
        /// <summary>本局已经领取的奖励节点。</summary>
        public List<int> claimed = new List<int>();
        /// <summary>本局累积的掉落明细。</summary>
        public List<Reward> loot = new List<Reward>();
        /// <summary>当前波次敌人的战斗状态。</summary>
        public List<Fighter> enemies = new List<Fighter>();
        /// <summary>按攻击或治疗来源汇总的统计。</summary>
        public List<BattleStatistic> battleStatistics = new List<BattleStatistic>();
        /// <summary>战斗结束后待结算的奖励。</summary>
        public BattleReward pendingBattleReward;
        /// <summary>已经记录的战斗奖励。</summary>
        public List<BattleReward> battleRewards = new List<BattleReward>();
        /// <summary>按事件发生顺序保存的旅途日志文字。</summary>
        public List<string> journal = new List<string>();
        /// <summary>与日志条目对应的旅途天数。</summary>
        public List<int> journalDays = new List<int>();
        /// <summary>与日志条目对应的运势。</summary>
        public List<JournalFortune> journalFortunes = new List<JournalFortune>();
        /// <summary>关联日志序号的属性与技能变化。</summary>
        public List<JournalModifier> journalModifiers = new List<JournalModifier>();
        /// <summary>记录日志进度使用的序号。</summary>
        public int journalSerial;
    }

    /// <summary>保存本场敌方单位的站位、生命、攻防和持续状态。</summary>
    [Serializable] public sealed class Fighter {
        /// <summary>战斗成员的展示名称。</summary>
        public string name;
        /// <summary>成员标识、站位、生命与攻防，以及中毒、灼烧、流血的伤害和各状态剩余回合数。</summary>
        public int memberId, slot, hp, maxHp, attack, defense, poison, burn, bleed, poisonTurns, burnTurns, bleedTurns, stunTurns;
    }
    /// <summary>单场战斗关联的旅途天数、经验和金币奖励。</summary>
    [Serializable] public sealed class BattleReward {
        /// <summary>奖励归属的天数、经验和金币。</summary>
        public int day, experience, gold;
    }
    /// <summary>通过日志序号关联该次事件带来的属性和技能变化。</summary>
    [Serializable] public sealed class JournalModifier {
        /// <summary>对应日志条目的序号。</summary>
        public int serial;
        /// <summary>该条日志关联的属性变化和技能名称。</summary>
        public string attributes, skillName;
    }

    /// <summary>玩家冒险存档的根对象，组合长期档案与进行中的旅程。</summary>
    [Serializable]
    public sealed class Save
    {
        /// <summary>存档结构版本。</summary>
        public int version = 1;
        /// <summary>跨局保存的玩家档案。</summary>
        public Profile profile = new Profile();
        /// <summary>尚未结束的旅程；无进行中的冒险时可为空。</summary>
        public Run run;
    }
}
