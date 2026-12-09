using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
#if !CAPYBARA_SERVER
using UnityEngine;
#endif

namespace CapybaraRebuild
{
    /// <summary>汇集玩法配置的读取入口；行表按访问解码，少量公共配置直接持有。</summary>
    [Serializable]
    public sealed class GameData
    {
        /// <summary>营地开放条件、消耗与基础产出。</summary>
        internal CapybaraConfig.CampBalance campBalance;
        /// <summary>旅程推进与结算数值。</summary>
        internal CapybaraConfig.JourneyBalance journeyBalance;
        /// <summary>战斗结算使用的公共数值。</summary>
        internal CapybaraConfig.BattleBalance battleBalance;
        /// <summary>战斗效果定义表。</summary>
        internal AdventureRows<CapybaraConfig.BattleEffectDefinition> battleEffects;
        /// <summary>技能触发与效果执行规则表。</summary>
        internal AdventureRows<CapybaraConfig.BattleSkillRule> battleSkillRules;
        /// <summary>常规冒险章节表。</summary>
        public AdventureRows<Chapter> chapters;
        /// <summary>每日旅程路线表。</summary>
        public AdventureRows<Chapter> dailyRoute;
        /// <summary>转盘及其奖池定义。</summary>
        public AdventureRows<WheelDefinition> wheels;
        /// <summary>各章节的地图与视差图层。</summary>
        public AdventureRows<ChapterMap> maps;
        /// <summary>可复现的开场事件安排。</summary>
        public RecordedOpening recordedOpening;
        /// <summary>开放伤害统计所需达到的进度。</summary>
        public StageGate damageStatisticsUnlock;
        /// <summary>重复挑战时敌方属性的调整规则。</summary>
        public EnemyRetry enemyRetry;
        /// <summary>挑战关卡的按需配置集合。</summary>
        public AdventureRows<Challenge> challenges;
        /// <summary>挑战选项的发放规则。</summary>
        public AdventureRows<ChallengeOffer> challengeOffers;
        /// <summary>爬塔阶段奖励宝箱。</summary>
        public AdventureRows<TowerChest> towerChests;
        /// <summary>按敌方人数划分的属性加成。</summary>
        public AdventureRows<EnemyNumberAttributes> enemyNumberAttributes;
        /// <summary>挑战波次的成长属性表达式。</summary>
        public string rogueWaveGrowth;
        /// <summary>天使治疗占生命上限的百分比。</summary>
        public int angelRecoveryPercent;
        /// <summary>天赋培养配置。</summary>
        public AdventureRows<Talent> talents;
        /// <summary>天赋阶位区间。</summary>
        public AdventureRows<TalentRank> talentRanks;
        /// <summary>坐骑、神器等营地藏品。</summary>
        public AdventureRows<Relic> relics;
        /// <summary>每日活跃奖励档位。</summary>
        public AdventureRows<ActivityReward> activity;
        /// <summary>天赋培养里程碑奖励。</summary>
        public AdventureRows<TalentMilestone> talentMilestones;
        /// <summary>旅途事件类型表。</summary>
        public AdventureRows<EventType> events;
        /// <summary>事件实际使用的内容配置。</summary>
        public AdventureRows<EventResource> resources;
        /// <summary>敌方阵容表。</summary>
        public AdventureRows<Monster> monsters;
        /// <summary>战斗成员属性与模型表。</summary>
        public AdventureRows<Member> members;
        /// <summary>局内技能与构筑条目。</summary>
        public AdventureRows<Skill> builds;
        /// <summary>刷新候选技能时各品质的抽取权重。</summary>
        public int[] skillRefreshWeights;
        /// <summary>掉落组与奖励明细。</summary>
        public AdventureRows<Drop> drops;
        /// <summary>道具目录。</summary>
        public AdventureRows<Item> items;
        /// <summary>宠物与战斗成员的对应配置。</summary>
        public AdventureRows<Pet> pets;
        /// <summary>可抽取的属性加成。</summary>
        public AdventureRows<Stat> stats;
        /// <summary>角色各等级的经验需求。</summary>
        public AdventureRows<Experience> experience;
        /// <summary>升级时应用的属性成长。</summary>
        public AdventureRows<Upgrade> upgrades;
        /// <summary>营地装备等级与属性。</summary>
        public AdventureRows<Gear> gear;
        /// <summary>营地的商品、装备和宝箱目录。</summary>
        public CampCatalog campCatalog;
        /// <summary>离线旅途停靠点生成规则。</summary>
        public OfflineJourneyStops offlineJourneyStops;
        /// <summary>旅途事件资源到场景模型的映射。</summary>
        public JourneyEventModels journeyEventModels;
        /// <summary>无需解码挑战正文即可用于导航的摘要。</summary>
        internal IReadOnlyList<ChallengeHeader> challengeHeaders;

#if !CAPYBARA_SERVER
        /// <summary>载入运行时使用的玩法配置。</summary>
        public static GameData Load() => AdventureCatalog.Load().Data;
#endif
    }

    /// <summary>定义主线章节的行进天数、事件队列、地图和奖励。</summary>
    [Serializable] public sealed class Chapter
    {
        /// <summary>章节名称、公共属性及普通、精英、首领和 NPC 的战斗属性。</summary>
        public string name, attributes, normalBattleAttr, eliteBattleAttr, bossBattleAttr, npcBattleAttr;
        /// <summary>章节标识、总天数、战斗回合上限、地图、成长组、速度加成和体力消耗。</summary>
        public int id, totalStage, maxRound, mapId, stageUpgradeGroup, speedAdd, stamina;
        /// <summary>困难节点、开局与常规事件、敌方组、奖励节点、返还体力、掉落组和额外技能。</summary>
        public int[] difficultStage, startEvent, normalEvent, monsterGroup, rewardStage, staminaReturn, dropID, addSkills;
        /// <summary>章节与行进金币对应的数值区间。</summary>
        public Range[] gold, journeyGold;
        /// <summary>旅途阶段与扫荡消耗。</summary>
        public int journeyStage, sweepCost;
        /// <summary>按阶段范围划分的事件队列。</summary>
        public QueueBand[] queue;
    }
    /// <summary>用章节及天数描述玩法入口的解锁门槛。</summary>
    [Serializable] public sealed class StageGate {
        /// <summary>解锁条件所需的章节和天数。</summary>
        public int chapter, stage;
    }
    /// <summary>决定离线旅途中可生成停靠事件的地图和天数范围。</summary>
    [Serializable] public sealed class OfflineJourneyStops
    {
        /// <summary>允许生成停靠点的章节长度、最早天数与结束范围百分比。</summary>
        public int minimumChapterDays, firstDay, lastDayPercent;
        /// <summary>可以出现钓鱼停靠点的地图标识。</summary>
        public int[] fishingMaps;
    }
    /// <summary>将事件资源映射到不同地图布局中的场景模型。</summary>
    [Serializable] public sealed class JourneyEventModels
    {
        /// <summary>事件模型图集的列数与行数。</summary>
        public int columns, rows;
        /// <summary>事件资源到模型的绑定。</summary>
        public JourneyModelBinding[] bindings;
        /// <summary>可放入旅途场景的模型定义。</summary>
        public JourneyModel[] models;
        /// <summary>布局时采用水上偏移的地图标识。</summary>
        public int[] seaMapIds;

        /// <summary>判断地图是否使用水上事件模型的布局偏移。</summary>
        /// <param name="mapId">地图配置标识。</param>
        public bool UsesSeaOffsets(int mapId) => seaMapIds!=null && Array.IndexOf(seaMapIds,mapId)>=0;
    }
    /// <summary>将事件资源标识绑定到对应的展示模型。</summary>
    [Serializable] public sealed class JourneyModelBinding {
        /// <summary>事件资源标识与对应场景模型标识。</summary>
        public int resourceId, modelId;
    }
    /// <summary>定义事件模型的美术、占用范围和水陆布局偏移。</summary>
    [Serializable] public sealed class JourneyModel
    {
        /// <summary>模型标识、图集位置与来源模型标识。</summary>
        public int id, cell, sourceModelId;
        /// <summary>用于展示该模型的美术资源。</summary>
        public string art;
        /// <summary>陆地与水上分别使用的纵向、横向偏移。</summary>
        public float landOffset, seaOffset, landOffsetX, seaOffsetX;
        /// <summary>世界布局边界与美术内容边界。</summary>
        public JourneyModelBounds worldBounds, artBounds;
    }
    /// <summary>以位置和尺寸描述模型内容或布局边界。</summary>
    [Serializable] public sealed class JourneyModelBounds
    {
        /// <summary>边界矩形的位置与宽高。</summary>
        public float x, y, width, height;
        /// <summary>边界是否具有可用面积。</summary>
        public bool HasArea => width>0 && height>0;
    }
    /// <summary>定义重试战斗时调整敌方属性的阈值与上限。</summary>
    [Serializable] public sealed class EnemyRetry {
        /// <summary>玩法解释的属性表达式。</summary>
        public string attributes;
        /// <summary>触发重试加成的阈值序列。</summary>
        public int[] thresholds;
        /// <summary>重试加成的上限。</summary>
        public int maximum;
    }
    /// <summary>保存指定章节的最高进度和尝试次数。</summary>
    [Serializable] public sealed class ChapterProgress {
        /// <summary>章节、该章进度及尝试次数。</summary>
        public int chapter, stage, attempts;
    }
    /// <summary>以掉落组标识关联一组奖励。</summary>
    [Serializable] public sealed class Drop {
        /// <summary>当前配置条目的标识。</summary>
        public int id;
        /// <summary>该配置关联的奖励列表。</summary>
        public Reward[] rewards;
    }
    /// <summary>关联宠物的显示名称与参与战斗的成员配置。</summary>
    [Serializable] public sealed class Pet {
        /// <summary>宠物标识及参与战斗的成员标识。</summary>
        public int id, memberId;
        /// <summary>界面显示名称。</summary>
        public string name;
    }
    /// <summary>从道具标识查找显示名称的基础配置。</summary>
    [Serializable] public sealed class Item {
        /// <summary>当前配置条目的标识。</summary>
        public int id;
        /// <summary>界面显示名称。</summary>
        public string name;
    }
    /// <summary>表示一个奖励项及其数量和概率配置。</summary>
    [Serializable] public sealed class Reward {
        /// <summary>奖励物品标识、份数与概率或权重配置。</summary>
        public int id, count, rate;
    }
    /// <summary>汇集营地装备、商店商品与开放条件。</summary>
    [Serializable] public sealed class CampCatalog
    {
        /// <summary>营地可用的装备目录。</summary>
        public EquipmentItem[] equipment;
        /// <summary>装备宝箱商品。</summary>
        public EquipmentChest[] chests;
        /// <summary>商店宝箱引用的掉落组。</summary>
        public Drop[] pools;
        /// <summary>钻石商品配置。</summary>
        public int[] diamonds;
        /// <summary>常规礼包与章节礼包。</summary>
        public CampGift[] gifts,chapterPacks;
        /// <summary>宝石商店的开放条件。</summary>
        public StageGate gemShopUnlock;
    }
    /// <summary>定义装备的槽位、品质、显示资源和属性。</summary>
    [Serializable] public sealed class EquipmentItem
    {
        /// <summary>装备标识、槽位类型与品质。</summary>
        public int id, type, quality;
        /// <summary>装备名称、图标与属性表达式。</summary>
        public string name, icon, attributes;
    }
    /// <summary>定义装备宝箱的价格、免费次数与掉落内容。</summary>
    [Serializable] public sealed class EquipmentChest
    {
        /// <summary>宝箱标识、价格道具、单抽和十抽价、原价、免费次数、快捷抽取、次数限制及金币配置。</summary>
        public int id, priceId, singlePrice, tenPrice, singlePriceOrigin, freeTimes, quickDraw, limitTimes, gold;
        /// <summary>首次抽取使用的预设条目。</summary>
        public int[] first;
        /// <summary>宝箱奖池的掉落概率配置。</summary>
        public Reward[] rates;
    }
    /// <summary>常规礼包或章节礼包的开放章节与奖励清单。</summary>
    [Serializable] public sealed class CampGift {
        /// <summary>礼包标识、类别与关联章节。</summary>
        public int id, type, chapter;
        /// <summary>该配置关联的奖励列表。</summary>
        public Reward[] rewards;
    }
    /// <summary>保存玩家在单个宝箱上的累计抽取及当日免费次数。</summary>
    [Serializable] public sealed class EquipmentChestProgress {
        /// <summary>宝箱标识、累计抽取次数和已用免费次数。</summary>
        public int id, draws, freeUses;
        /// <summary>免费次数计数所属的游戏日。</summary>
        public string freeDay;
    }
    /// <summary>定义单个挑战关卡的入场要求、波次及奖励。</summary>
    [Serializable] public sealed class Challenge
    {
        /// <summary>挑战模式、线路、标识、等级、解锁要求、入场费用、逻辑地图、美术地图与开局技能。</summary>
        public int mode, track, id, level, unlock, fee, mapId, artMapId, firstSkill;
        /// <summary>入场门票标识与使用上限。</summary>
        public int ticketId, ticketLimit;
        /// <summary>旧进度下的可用标记。</summary>
        public bool legacyAvailable;
        /// <summary>奖励阶段与对应掉落组。</summary>
        public int[] rewardStage, dropID;
        /// <summary>挑战公共属性与各类敌人的战斗属性。</summary>
        public string attributes, normalBattleAttr, eliteBattleAttr, bossBattleAttr;
        /// <summary>界面显示名称。</summary>
        public string name;
        /// <summary>依次结算的挑战波次。</summary>
        public ChallengeWave[] waves;
        /// <summary>达成条件后发放的奖励。</summary>
        public Reward[] prizes;
    }
    /// <summary>按当日活跃点数解锁的一档奖励。</summary>
    [Serializable] public sealed class ActivityReward {
        /// <summary>活跃奖励标识与领取阈值。</summary>
        public int id,threshold;
        /// <summary>达成条件后发放的奖励。</summary>
        public Reward[] prizes;
    }
    /// <summary>营地中可收集、购买或装备的藏品配置。</summary>
    [Serializable] public sealed class Relic {
        /// <summary>藏品标识、类别及关联道具。</summary>
        public int id,kind,token;
        /// <summary>显示名称及用于结算的属性表达式。</summary>
        public string name,attributes;
    }
    /// <summary>定义一项天赋的培养条件、消耗与成长效果。</summary>
    [Serializable] public sealed class Talent {
        /// <summary>天赋标识、等级、培养消耗、经验与属性类型。</summary>
        public int id, levels, cost, experience, type;
        /// <summary>培养加成、完成条件或效果，以及对应显示文字。</summary>
        public string attributes, completion, name, description;
    }
    /// <summary>将天赋等级范围映射为显示阶位。</summary>
    [Serializable] public sealed class TalentRank {
        /// <summary>该配置覆盖的起止位置。</summary>
        public int first, last;
        /// <summary>界面显示名称。</summary>
        public string name;
    }
    /// <summary>定义达到培养阶段时可获得的奖励。</summary>
    [Serializable] public sealed class TalentMilestone {
        /// <summary>里程碑要求的等级、类型与进阶阶段。</summary>
        public int level, kind, evolution;
        /// <summary>奖励内容、图标、名称及说明。</summary>
        public string reward, icon, name, description;
    }
    /// <summary>定义单波挑战的敌人、事件、成长及奖励。</summary>
    [Serializable] public sealed class ChallengeWave
    {
        /// <summary>本波次使用的战斗成员与阵容组。</summary>
        public int[] members, groups;
        /// <summary>波次事件标识与后续技能配置。</summary>
        public int eventId, afterSkill;
        /// <summary>本波次可供选择的行动或奖励。</summary>
        public ChallengeOption[] options;
        /// <summary>基础属性与成长表达式。</summary>
        public string attrs, growth;
        /// <summary>达成条件后发放的奖励。</summary>
        public Reward[] prizes;
    }
    /// <summary>描述挑战中一项可选的敌人、事件或技能。</summary>
    [Serializable] public sealed class ChallengeOption {
        /// <summary>选项标识、类型、抽取权重及关联的成员、事件点和技能构筑。</summary>
        public int id, type, weight, memberId, eventPointId, buildId;
    }
    /// <summary>定义挑战中分几轮发放选项以及每轮可选数量。</summary>
    [Serializable] public sealed class ChallengeOffer {
        /// <summary>发放规则标识、候选数、可选数、轮数与来源。</summary>
        public int id, count, picks, rounds, source;
        /// <summary>规则所属赛季。</summary>
        public bool season;
    }
    /// <summary>定义满足爬塔楼层条件后可领取的奖励。</summary>
    [Serializable] public sealed class TowerChest {
        /// <summary>爬塔线路与楼层要求。</summary>
        public int tower,floors;
        /// <summary>界面显示名称。</summary>
        public string name;
        /// <summary>宝箱内的奖励。</summary>
        public Reward reward;
    }
    /// <summary>按敌人数目及阵容类型选择战斗属性加成。</summary>
    [Serializable] public sealed class EnemyNumberAttributes {
        /// <summary>该组属性对应的敌方人数。</summary>
        public int count;
        /// <summary>该人数下普通、精英和首领敌人的属性。</summary>
        public int[] normalAttr,eliteAttr,bossAttr;
    }
    /// <summary>按模式与线路持久化玩家的挑战通关进度。</summary>
    [Serializable] public sealed class ChallengeProgress
    {
        /// <summary>存档记录的挑战模式、线路与胜场。</summary>
        public int mode, track, wins;
        /// <summary>存档是否包含按关卡标识记录的通关数据。</summary>
        public bool hasClearIds;
        /// <summary>已通关挑战关卡的标识集合。</summary>
        public List<int> clearedLevels;
    }
    /// <summary>保存数值抽取使用的上下界。</summary>
    [Serializable] public sealed class Range {
        /// <summary>配置区间的上下边界。</summary>
        public int min, max;
    }
    /// <summary>将一段旅途天数映射到候选事件队列。</summary>
    [Serializable] public sealed class QueueBand {
        /// <summary>该配置覆盖的起止位置。</summary>
        public int first, last;
        /// <summary>该阶段内的候选事件。</summary>
        public QueueEntry[] entries;
    }
    /// <summary>指定一种事件及其在队列里的数量。</summary>
    [Serializable] public sealed class QueueEntry {
        /// <summary>事件标识与入队数量。</summary>
        public int id, count;
    }
    /// <summary>定义一种旅途事件及其候选资源。</summary>
    [Serializable] public sealed class EventType {
        /// <summary>事件标识与处理类别。</summary>
        public int id, kind;
        /// <summary>事件实际使用的内容配置。</summary>
        public int[] resources;
    }
    /// <summary>描述旅途事件选中后使用的展示资源及关联玩法。</summary>
    [Serializable] public sealed class EventResource
    {
        /// <summary>事件资源标识、抽取权重、关联转盘与运势类型。</summary>
        public int id, weight, wheelId, fortuneType;
        /// <summary>资源路径、转盘故事与操作文案。</summary>
        public string path, wheelStory, wheelAction;
        /// <summary>该资源可触发的战斗阵容。</summary>
        public int[] battleGroups;
        /// <summary>事件是否使用多波战斗。</summary>
        public bool multiWave;
    }
    /// <summary>定义敌方阵容的成员、站位和入战模式。</summary>
    [Serializable] public sealed class Monster {
        /// <summary>阵容标识、所属组、战斗类型、难度及入战方式。</summary>
        public int id, group, battleType, difficult, enterBattleMode;
        /// <summary>阵容的基础速度。</summary>
        public float baseSpeed;
        /// <summary>阵容成员与各自的站位。</summary>
        public int[] members, slots;
    }
    /// <summary>定义战斗成员的基础属性、模型与攻击表现。</summary>
    [Serializable] public sealed class Member
    {
        /// <summary>成员标识、模型标识与角色类型。</summary>
        public int id, modelId, roleType;
        /// <summary>显示名称及用于结算的属性表达式。</summary>
        public string name, attributes;
        /// <summary>击败该成员获得的经验。</summary>
        public int[] dropExp;
        /// <summary>模型显示比例与近战站位偏移。</summary>
        public float modelScale, meleeOffset;
        /// <summary>该成员是否采用远程攻击表现。</summary>
        public bool rangedAttack;
    }
    /// <summary>定义转盘扇区、奖励和角度偏移。</summary>
    [Serializable]
    public sealed class WheelDefinition
    {
        /// <summary>当前配置条目的标识。</summary>
        public int id;
        /// <summary>转盘布局的角度偏移。</summary>
        public float offsetAngle;
        /// <summary>该配置关联的奖励列表。</summary>
        public WheelReward[] rewards;

        /// <summary>计算指定转盘扇区的中心角。</summary>
        /// <param name="index">目标条目在当前序列中的位置。</param>
        public float SectorCenter(int index)
        {
            int total = rewards.Sum(reward => reward.showWeight);
            int previous = rewards.Take(index).Sum(reward => reward.showWeight);
            return 90f - (previous + rewards[index].showWeight * .5f) * 360f / total;
        }

        /// <summary>计算指针停在目标奖励时的转盘角度。</summary>
        /// <param name="index">目标条目在当前序列中的位置。</param>
        internal float StopAngle(int index)
        {
            const float turn=360;
            float delta=offsetAngle-(90-SectorCenter(index));
            return offsetAngle-4*turn-(delta-turn*(float)Math.Floor(delta/turn));
        }
    }

    /// <summary>定义单个扇区的奖励内容、抽取权重与显示样式。</summary>
    [Serializable]
    public sealed class WheelReward
    {
        /// <summary>奖励标识、抽取和展示权重、奖励类别、数量与颜色配置。</summary>
        public int id, weight, showWeight, kind, value, color;
        /// <summary>奖励目标、标签、结果文字、图标与文字颜色。</summary>
        public string target, label, result, icon, textColor;
        /// <summary>扇区文字使用的样式。</summary>
        public int textStyle;
    }

    /// <summary>用固定种子和事件节点描述可重现的开场旅程。</summary>
    [Serializable]
    public sealed class RecordedOpening
    {
        /// <summary>开场回放使用的章节、随机种子、敌方模型，以及固定转盘和战斗的发生时机与内容。</summary>
        public int chapter, seed, enemyModel, wheelDay, wheelEvent, wheelResource, wheelReward, battleDay, battleEvent;
    }

    /// <summary>定义地图图层、视差速度及显示资源。</summary>
    [Serializable]
    public sealed class ChapterMap
    {
        /// <summary>当前配置条目的标识。</summary>
        public int id;
        /// <summary>地图地面的基色。</summary>
        public string groundColor;
        /// <summary>天空、远景、中景与地面的美术条目。</summary>
        public int[] sky, far, middle, ground;
        /// <summary>远景与云层的视差滚动速度。</summary>
        public float farSpeed, cloudSpeed;
        /// <summary>当前地图是否具备配置中的美术层。</summary>
        public bool hasArt;
    }

    /// <summary>描述局内技能候选的前置条件、权重、属性与显示信息。</summary>
    [Serializable] public sealed class Skill
    {
        /// <summary>技能条目标识、分组、等级、品质、抽取权重、解锁章节、战斗技能、回血与初始护盾。</summary>
        public int id, groupId, level, quality, weight, unlockChapter, skillId, recoverHp, initShield;
        /// <summary>技能类型、角色来源、图标与徽记图集标识及特殊消耗。</summary>
        public int kind, heroSource, iconAtlasId, badgeAtlasId, demonCost;
        /// <summary>获得来源、合成条件、需移除的技能组与外部来源。</summary>
        public int[] source, compose, deleteGroup, outsideSource;
        /// <summary>名称、角色与技能加成、各级说明、前置技能组、图标及徽记。</summary>
        public string name, attributes, skillAttributes, description, upgradeDescription, fullDescription, needGroup, icon, badge;
    }
    /// <summary>定义可按权重抽取的一组属性。</summary>
    [Serializable] public sealed class Stat {
        /// <summary>属性条目标识与抽取权重。</summary>
        public int id, weight;
        /// <summary>玩法解释的属性表达式。</summary>
        public string attributes;
    }
    /// <summary>定义营地装备等级关联的名称与属性。</summary>
    [Serializable] public sealed class Gear {
        /// <summary>当前配置条目的标识。</summary>
        public int id;
        /// <summary>显示名称及用于结算的属性表达式。</summary>
        public string name, attributes;
    }
    /// <summary>描述经验组中从当前等级升到下一级所需的经验。</summary>
    [Serializable] public sealed class Experience {
        /// <summary>条目标识、当前等级、经验组及升至下级所需经验。</summary>
        public int id, lv, groupId, expToNext;
    }
    /// <summary>决定一组升级记录带来的攻防与额外属性。</summary>
    [Serializable] public sealed class Upgrade {
        /// <summary>成长条目标识、分组、攻击与生命提升值。</summary>
        public int id, group, attackUpgrade, hpUpgrade;
        /// <summary>附加属性表达式。</summary>
        public string attr;
    }

    /// <summary>以 48 位内部状态生成可复现的开场随机序列。</summary>
    internal sealed class OriginalRandom
    {
        /// <summary>随机序列的当前内部状态；每次取值后推进。</summary>
        private ulong state;

        /// <summary>用给定种子初始化可复现的随机序列。</summary>
        /// <param name="seed">用于复现随机序列的种子。</param>
        internal OriginalRandom(int seed) => state=unchecked((ulong)(long)seed);

        /// <summary>推进随机状态并返回整数。</summary>
        internal int NextInt() => unchecked((int)Step(ref state));

        /// <summary>在调用者给出的范围内生成随机数。</summary>
        /// <param name="min">闭区间下界。</param>
        /// <param name="max">开区间上界；范围不足以抽取多个值时返回下界。</param>
        internal int Range(int min,int max) => min>=max-1?min:min+(int)(Step(ref state)%(uint)(max-min));

        /// <summary>推进一次随机数生成器的内部状态。</summary>
        /// <param name="state">按引用读写的 48 位线性同余状态。</param>
        internal static uint Step(ref ulong state)
        {
            state=unchecked(state*25214903917UL+11UL)&((1UL<<48)-1);
            return (uint)(state>>16);
        }
    }

    /// <summary>由局种子、关卡和用途编号派生的伪随机序列。同一输入按相同顺序取数即可复现玩法结果。</summary>
    public sealed class SeededRandom
    {
        /// <summary>随机序列的当前内部状态；每次取值后推进。</summary>
        private uint state;
        /// <summary>初始化玩法使用的有种子随机源。</summary>
        /// <param name="seed">用于复现随机序列的种子。</param>
        /// <param name="stage">当前关卡阶段或旅途天数。</param>
        /// <param name="stream">为同一局的不同随机用途分配的流编号。</param>
        public SeededRandom(int seed, int stage, int stream)
        {
            unchecked { state = (uint)seed ^ ((uint)stage * 2654435761u) ^ ((uint)stream * 2246822519u); }
            if (state == 0) state = 0x9E3779B9;
        }

        /// <summary>从当前随机序列中取下一个值。</summary>
        /// <param name="exclusive">不包含在结果中的整数上界。</param>
        public int Next(int exclusive)
        {
            if (exclusive <= 0) throw new ArgumentOutOfRangeException(nameof(exclusive));
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (int)(state % (uint)exclusive);
        }

        /// <summary>按累计权重抽取一个候选，每项权重至少为一；空集合返回默认值。</summary>
        /// <param name="items">参与选择或展示的候选集合。</param>
        /// <param name="weight">从候选项取得权重的函数，抽取时权重至少取 1。</param>
        public T Weighted<T>(IReadOnlyList<T> items, Func<T, int> weight)
        {
            if (items.Count == 0) return default;
            var total = items.Sum(item => Math.Max(1, weight(item)));
            var roll = Next(total);
            foreach (var item in items)
            {
                roll -= Math.Max(1, weight(item));
                if (roll < 0) return item;
            }
            throw new InvalidOperationException("Invalid weighted pool.");
        }
    }

    /// <summary>按属性键累计基础值和加成，为战斗结算提供最终数值。</summary>
    public sealed class Attributes
    {
        /// <summary>按属性键累计的角色数值。</summary>
        private readonly Dictionary<string,float> values = new Dictionary<string,float>(StringComparer.OrdinalIgnoreCase);

        /// <summary>以原值叠加配置中的各项属性。</summary>
        /// <param name="source">用竖线分隔的属性表达式，例如 Attack=10|HPMax=100。</param>
        public void Add(string source) => AddScaled(source, 1);

        /// <summary>按倍率叠加配置中的属性值。</summary>
        /// <param name="source">用竖线分隔的键值对；无法解析的项会跳过。</param>
        /// <param name="multiplier">应用到基础值的倍率。</param>
        internal void AddScaled(string source,float multiplier)
        {
            foreach (var term in (source ?? "").Split('|'))
            {
                var pair = term.Split('=');
                if (pair.Length != 2 || !float.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) continue;
                string key=pair[0].Trim();
                values[key] = Get(key) + value * multiplier;
            }
        }

        /// <summary>读取未经百分比加成的累计值；尚未记录的属性返回 0。</summary>
        /// <param name="key">用于定位条目的键。</param>
        public float Get(string key) => values.TryGetValue(key, out var value) ? value : 0;
        /// <summary>将配置属性累计到当前属性集合。</summary>
        /// <param name="key">用于定位条目的键。</param>
        /// <param name="amount">本次增加、扣除或显示的数值。</param>
        internal void Add(string key,float amount) => values[key] = Get(key) + amount;
        /// <summary>将基础值乘以同名百分比加成，再四舍五入为战斗使用的整数属性。</summary>
        /// <param name="key">用于定位条目的键。</param>
        public int Stat(string key) => (int)Math.Round(Get(key) * Math.Max(0, 1 + Get(key + "%") / 100));

        /// <summary>将敌方基础属性转换到战斗使用的表示。</summary>
        internal void ConvertEnemyBase()
        {
            Convert("Attack");
            Convert("HPMax");
            Convert("Defence");

            // 将本属性与全局百分比各乘一次，随后移除加成键，防止后续取值时再次放大。
            void Convert(string key)
            {
                values[key]=Get(key)*Math.Max(0,1+Get(key+"%")/100)*Math.Max(0,1+Get("Global"+key+"%")/100);
                values.Remove(key+"%");
                values.Remove("Global"+key+"%");
            }
        }

        /// <summary>计算敌方指定属性用于战斗结算的数值。</summary>
        /// <param name="key">用于定位条目的键。</param>
        /// <param name="factor">应用于基础值的倍率。</param>
        internal int EnemyStat(string key,double factor=1)
        {
            double amount=Get(key)*factor;
            return amount>=int.MaxValue?int.MaxValue:amount<=0?0:(int)Math.Round(amount,MidpointRounding.ToEven);
        }
    }
}
