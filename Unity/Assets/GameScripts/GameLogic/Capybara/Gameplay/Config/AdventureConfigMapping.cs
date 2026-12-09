using System.Linq;
using Luban;
using Config = CapybaraConfig;

namespace CapybaraRebuild
{
    /// <summary>把 Luban 生成类型映射为玩法可读的数据。单例数值直接读取，多行表保留索引和解码函数。</summary>
    internal static class AdventureConfigMapping
    {
        /// <summary>组装 GameData。单值表在此读取，行表只绑定索引和解码函数，访问具体行时再创建玩法对象。</summary>
        /// <param name="source">当前版本的表目录及其行索引。</param>
        /// <param name="stops">离线旅途停靠点配置。</param>
        /// <param name="models">可用的模型配置集合。</param>
        internal static GameData Create(AdventureConfigIndex source, Config.OfflineJourneyStops stops, Config.JourneyEventModels models) =>
            new GameData
            {
                campBalance = source.Value(nameof(Config.GameData.CampBalance), b => new Config.CampBalance(b)),
                journeyBalance = source.Value(nameof(Config.GameData.JourneyBalance), b => new Config.JourneyBalance(b)),
                battleBalance = source.Value(nameof(Config.GameData.BattleBalance), b => new Config.BattleBalance(b)),
                battleEffects = source.Rows(nameof(Config.GameData.BattleEffects), b => new Config.BattleEffectDefinition(b)),
                battleSkillRules = source.Rows(nameof(Config.GameData.BattleSkillRules), b => new Config.BattleSkillRule(b)),
                chapters = source.Rows(nameof(Config.GameData.Chapters), b => Convert(new Config.Chapter(b))),
                dailyRoute = source.Rows(nameof(Config.GameData.DailyRoute), b => Convert(new Config.Chapter(b))),
                wheels = source.Rows(nameof(Config.GameData.Wheels), b => Convert(new Config.WheelDefinition(b))),
                maps = source.Rows(nameof(Config.GameData.Maps), b => Convert(new Config.ChapterMap(b))),
                recordedOpening = source.Value(nameof(Config.GameData.RecordedOpening), b => Convert(new Config.RecordedOpening(b))),
                damageStatisticsUnlock = source.Value(nameof(Config.GameData.DamageStatisticsUnlock), b => Convert(new Config.StageGate(b))),
                enemyRetry = source.Value(nameof(Config.GameData.EnemyRetry), b => Convert(new Config.EnemyRetry(b))),
                challenges = source.Rows(nameof(Config.GameData.Challenges), b => Convert(new Config.Challenge(b))),
                challengeOffers = source.Rows(nameof(Config.GameData.ChallengeOffers), b => Convert(new Config.ChallengeOffer(b))),
                towerChests = source.Rows(nameof(Config.GameData.TowerChests), b => Convert(new Config.TowerChest(b))),
                enemyNumberAttributes = source.Rows(nameof(Config.GameData.EnemyNumberAttributes), b => Convert(new Config.EnemyNumberAttributes(b))),
                rogueWaveGrowth = source.Value(nameof(Config.GameData.RogueWaveGrowth), b => b.ReadString()),
                angelRecoveryPercent = source.Value(nameof(Config.GameData.AngelRecoveryPercent), b => b.ReadInt()),
                talents = source.Rows(nameof(Config.GameData.Talents), b => Convert(new Config.Talent(b))),
                talentRanks = source.Rows(nameof(Config.GameData.TalentRanks), b => Convert(new Config.TalentRank(b))),
                relics = source.Rows(nameof(Config.GameData.Relics), b => Convert(new Config.Relic(b))),
                activity = source.Rows(nameof(Config.GameData.Activity), b => Convert(new Config.ActivityReward(b))),
                talentMilestones = source.Rows(nameof(Config.GameData.TalentMilestones), b => Convert(new Config.TalentMilestone(b))),
                events = source.Rows(nameof(Config.GameData.Events), b => Convert(new Config.EventType(b))),
                resources = source.Rows(nameof(Config.GameData.Resources), b => Convert(new Config.EventResource(b))),
                monsters = source.Rows(nameof(Config.GameData.Monsters), b => Convert(new Config.Monster(b))),
                members = source.Rows(nameof(Config.GameData.Members), b => Convert(new Config.Member(b))),
                builds = source.Rows(nameof(Config.GameData.Builds), b => Convert(new Config.Skill(b))),
                skillRefreshWeights = source.Value(nameof(Config.GameData.SkillRefreshWeights), ReadInts),
                drops = source.Rows(nameof(Config.GameData.Drops), b => Convert(new Config.Drop(b))),
                items = source.Rows(nameof(Config.GameData.Items), b => Convert(new Config.Item(b))),
                pets = source.Rows(nameof(Config.GameData.Pets), b => Convert(new Config.Pet(b))),
                stats = source.Rows(nameof(Config.GameData.Stats), b => Convert(new Config.Stat(b))),
                experience = source.Rows(nameof(Config.GameData.Experience), b => Convert(new Config.Experience(b))),
                upgrades = source.Rows(nameof(Config.GameData.Upgrades), b => Convert(new Config.Upgrade(b))),
                gear = source.Rows(nameof(Config.GameData.Gear), b => Convert(new Config.Gear(b))),
                campCatalog = source.Value(nameof(Config.GameData.CampCatalog), b => Convert(new Config.CampCatalog(b))),
                offlineJourneyStops = Convert(stops),
                journeyEventModels = Convert(models),
                challengeHeaders = source.ChallengeHeaders
            };

        /// <summary>把配置中的整数序列转换成运行时数组。</summary>
        /// <param name="buffer">存放读写中间结果的缓冲区。</param>
        private static int[] ReadInts(ByteBuf buffer)
        {
            var values = new int[buffer.ReadSize()];
            for (int i = 0; i < values.Length; i++) values[i] = buffer.ReadInt();
            return values;
        }

        /// <summary>映射活跃度门槛和对应奖品，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 ActivityReward 记录。</param>
        private static ActivityReward Convert(Config.ActivityReward source) =>
            new ActivityReward
            {
                id = source.Id,
                threshold = source.Threshold,
                prizes = source.Prizes.Select(Convert).ToArray(),
            };

        /// <summary>映射营地商品、宝箱和装备目录，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 CampCatalog 记录。</param>
        private static CampCatalog Convert(Config.CampCatalog source) =>
            new CampCatalog
            {
                equipment = source.Equipment.Select(Convert).ToArray(),
                chests = source.Chests.Select(Convert).ToArray(),
                pools = source.Pools.Select(Convert).ToArray(),
                diamonds = source.Diamonds,
                gifts = source.Gifts.Select(Convert).ToArray(),
                chapterPacks = source.ChapterPacks.Select(Convert).ToArray(),
                gemShopUnlock = Convert(source.GemShopUnlock),
            };

        /// <summary>映射礼包的章节条件和奖励，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 CampGift 记录。</param>
        private static CampGift Convert(Config.CampGift source) =>
            new CampGift
            {
                id = source.Id,
                type = source.Type,
                chapter = source.Chapter ?? 0,
                rewards = source.Rewards.Select(Convert).ToArray(),
            };

        /// <summary>映射挑战的入场条件、波次和奖品，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 Challenge 记录。</param>
        private static Challenge Convert(Config.Challenge source) =>
            new Challenge
            {
                mode = source.Mode,
                track = source.Track,
                id = source.Id,
                level = source.Level,
                unlock = source.Unlock,
                fee = source.Fee,
                mapId = source.MapId ?? 0,
                artMapId = source.ArtMapId ?? 0,
                firstSkill = source.FirstSkill ?? 0,
                ticketId = source.TicketId ?? 0,
                ticketLimit = source.TicketLimit ?? 0,
                legacyAvailable = source.LegacyAvailable ?? false,
                rewardStage = source.RewardStage?.Values,
                dropID = source.DropID?.Values,
                attributes = source.Attributes,
                normalBattleAttr = source.NormalBattleAttr,
                eliteBattleAttr = source.EliteBattleAttr,
                bossBattleAttr = source.BossBattleAttr,
                name = source.Name,
                waves = source.Waves.Select(Convert).ToArray(),
                prizes = source.Prizes.Select(Convert).ToArray(),
            };

        /// <summary>映射挑战的候选规模、可选次数及轮数，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 ChallengeOffer 记录。</param>
        private static ChallengeOffer Convert(Config.ChallengeOffer source) =>
            new ChallengeOffer
            {
                id = source.Id,
                count = source.Count,
                picks = source.Picks,
                rounds = source.Rounds,
                source = source.Source,
                season = source.Season,
            };

        /// <summary>映射挑战选项及关联的敌人、事件和技能标识，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 ChallengeOption 记录。</param>
        private static ChallengeOption Convert(Config.ChallengeOption source) =>
            new ChallengeOption
            {
                id = source.Id,
                type = source.Type,
                weight = source.Weight,
                memberId = source.MemberId,
                eventPointId = source.EventPointId,
                buildId = source.BuildId,
            };

        /// <summary>映射波次中的阵容、事件和选项，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 ChallengeWave 记录。</param>
        private static ChallengeWave Convert(Config.ChallengeWave source) =>
            new ChallengeWave
            {
                members = source.Members,
                groups = source.Groups?.Values,
                eventId = source.EventId ?? 0,
                afterSkill = source.AfterSkill ?? 0,
                options = source.Options?.Values?.Select(Convert).ToArray(),
                attrs = source.Attrs,
                growth = source.Growth,
                prizes = source.Prizes?.Values?.Select(Convert).ToArray(),
            };

        /// <summary>映射章节的事件队列、战斗参数和奖励，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 Chapter 记录。</param>
        private static Chapter Convert(Config.Chapter source) =>
            new Chapter
            {
                name = source.Name,
                attributes = source.Attributes,
                normalBattleAttr = source.NormalBattleAttr,
                eliteBattleAttr = source.EliteBattleAttr,
                bossBattleAttr = source.BossBattleAttr,
                npcBattleAttr = source.NpcBattleAttr,
                id = source.Id,
                totalStage = source.TotalStage,
                maxRound = source.MaxRound,
                mapId = source.MapId,
                stageUpgradeGroup = source.StageUpgradeGroup,
                speedAdd = source.SpeedAdd,
                stamina = source.Stamina,
                difficultStage = source.DifficultStage,
                startEvent = source.StartEvent,
                normalEvent = source.NormalEvent,
                monsterGroup = source.MonsterGroup,
                rewardStage = source.RewardStage,
                staminaReturn = source.StaminaReturn,
                dropID = source.DropID,
                addSkills = source.AddSkills,
                gold = source.Gold.Select(Convert).ToArray(),
                journeyGold = source.JourneyGold.Select(Convert).ToArray(),
                journeyStage = source.JourneyStage,
                sweepCost = source.SweepCost,
                queue = source.Queue.Select(Convert).ToArray(),
            };

        /// <summary>映射地图的图层资源和视差参数，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 ChapterMap 记录。</param>
        private static ChapterMap Convert(Config.ChapterMap source) =>
            new ChapterMap
            {
                id = source.Id,
                groundColor = source.GroundColor,
                sky = source.Sky,
                far = source.Far,
                middle = source.Middle,
                ground = source.Ground?.Values,
                farSpeed = source.FarSpeed,
                cloudSpeed = source.CloudSpeed,
                hasArt = source.HasArt,
            };

        /// <summary>映射掉落组和奖励明细，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 Drop 记录。</param>
        private static Drop Convert(Config.Drop source) =>
            new Drop
            {
                id = source.Id,
                rewards = source.Rewards.Select(Convert).ToArray(),
            };

        /// <summary>映射按敌方人数区分的战斗属性，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 EnemyNumberAttributes 记录。</param>
        private static EnemyNumberAttributes Convert(Config.EnemyNumberAttributes source) =>
            new EnemyNumberAttributes
            {
                count = source.Count,
                normalAttr = source.NormalAttr,
                eliteAttr = source.EliteAttr,
                bossAttr = source.BossAttr,
            };

        /// <summary>映射重试战斗时的阈值和属性加成，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 EnemyRetry 记录。</param>
        private static EnemyRetry Convert(Config.EnemyRetry source) =>
            new EnemyRetry
            {
                attributes = source.Attributes,
                thresholds = source.Thresholds,
                maximum = source.Maximum,
            };

        /// <summary>映射装备宝箱价格、首抽和概率配置，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 EquipmentChest 记录。</param>
        private static EquipmentChest Convert(Config.EquipmentChest source) =>
            new EquipmentChest
            {
                id = source.Id,
                priceId = source.PriceId,
                singlePrice = source.SinglePrice,
                tenPrice = source.TenPrice,
                singlePriceOrigin = source.SinglePriceOrigin,
                freeTimes = source.FreeTimes,
                quickDraw = source.QuickDraw,
                limitTimes = source.LimitTimes,
                gold = source.Gold,
                first = source.First,
                rates = source.Rates.Select(Convert).ToArray(),
            };

        /// <summary>映射装备的槽位类别、品质和属性，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 EquipmentItem 记录。</param>
        private static EquipmentItem Convert(Config.EquipmentItem source) =>
            new EquipmentItem
            {
                id = source.Id,
                type = source.Type,
                quality = source.Quality,
                name = source.Name,
                icon = source.Icon,
                attributes = source.Attributes,
            };

        /// <summary>映射事件美术及其关联的战斗和转盘，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 EventResource 记录。</param>
        private static EventResource Convert(Config.EventResource source) =>
            new EventResource
            {
                id = source.Id,
                weight = source.Weight,
                wheelId = source.WheelId,
                fortuneType = source.FortuneType ?? 0,
                path = source.Path,
                wheelStory = source.WheelStory,
                wheelAction = source.WheelAction,
                battleGroups = source.BattleGroups?.Values,
                multiWave = source.MultiWave ?? false,
            };

        /// <summary>映射事件类型和候选资源，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 EventType 记录。</param>
        private static EventType Convert(Config.EventType source) =>
            new EventType
            {
                id = source.Id,
                kind = source.Kind,
                resources = source.Resources,
            };

        /// <summary>映射经验组各等级的升级需求，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 Experience 记录。</param>
        private static Experience Convert(Config.Experience source) =>
            new Experience
            {
                id = source.Id,
                lv = source.Lv,
                groupId = source.GroupId,
                expToNext = source.ExpToNext,
            };

        /// <summary>映射装备等级的名称和属性，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 Gear 记录。</param>
        private static Gear Convert(Config.Gear source) =>
            new Gear
            {
                id = source.Id,
                name = source.Name,
                attributes = source.Attributes,
            };

        /// <summary>映射道具标识和显示名称，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 Item 记录。</param>
        private static Item Convert(Config.Item source) =>
            new Item
            {
                id = source.Id,
                name = source.Name,
            };

        /// <summary>映射旅途事件、模型及水陆地图之间的绑定，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 JourneyEventModels 记录。</param>
        private static JourneyEventModels Convert(Config.JourneyEventModels source) =>
            new JourneyEventModels
            {
                columns = source.Columns,
                rows = source.Rows,
                bindings = source.Bindings.Select(Convert).ToArray(),
                models = source.Models.Select(Convert).ToArray(),
                seaMapIds = source.SeaMapIds,
            };

        /// <summary>映射模型显示范围和水陆布局偏移，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 JourneyModel 记录。</param>
        private static JourneyModel Convert(Config.JourneyModel source) =>
            new JourneyModel
            {
                id = source.Id,
                cell = source.Cell,
                sourceModelId = source.SourceModelId,
                art = source.Art,
                landOffset = source.LandOffset,
                seaOffset = source.SeaOffset,
                landOffsetX = source.LandOffsetX,
                seaOffsetX = source.SeaOffsetX,
                worldBounds = Convert(source.WorldBounds),
                artBounds = Convert(source.ArtBounds),
            };

        /// <summary>映射事件资源到模型标识的关系，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 JourneyModelBinding 记录。</param>
        private static JourneyModelBinding Convert(Config.JourneyModelBinding source) =>
            new JourneyModelBinding
            {
                resourceId = source.ResourceId,
                modelId = source.ModelId,
            };

        /// <summary>映射模型边界的位置与尺寸，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 JourneyModelBounds 记录。</param>
        private static JourneyModelBounds Convert(Config.JourneyModelBounds source) =>
            source == null ? null : new JourneyModelBounds
            {
                x = source.X,
                y = source.Y,
                width = source.Width,
                height = source.Height,
            };

        /// <summary>映射战斗成员的属性、模型和攻击表现，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 Member 记录。</param>
        private static Member Convert(Config.Member source) =>
            new Member
            {
                id = source.Id,
                modelId = source.ModelId,
                roleType = source.RoleType,
                name = source.Name,
                attributes = source.Attributes,
                dropExp = source.DropExp,
                modelScale = source.ModelScale ?? 0f,
                meleeOffset = source.MeleeOffset,
                rangedAttack = source.RangedAttack,
            };

        /// <summary>映射敌方阵容、站位和入战模式，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 Monster 记录。</param>
        private static Monster Convert(Config.Monster source) =>
            new Monster
            {
                id = source.Id,
                group = source.Group,
                battleType = source.BattleType,
                difficult = source.Difficult,
                enterBattleMode = source.EnterBattleMode,
                baseSpeed = source.BaseSpeed,
                members = source.Members,
                slots = source.Slots,
            };

        /// <summary>映射离线旅途停靠条件和钓鱼地图，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 OfflineJourneyStops 记录。</param>
        private static OfflineJourneyStops Convert(Config.OfflineJourneyStops source) =>
            new OfflineJourneyStops
            {
                minimumChapterDays = source.MinimumChapterDays,
                firstDay = source.FirstDay,
                lastDayPercent = source.LastDayPercent,
                fishingMaps = source.FishingMaps,
            };

        /// <summary>映射宠物及其关联的战斗成员，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 Pet 记录。</param>
        private static Pet Convert(Config.Pet source) =>
            new Pet
            {
                id = source.Id,
                memberId = source.MemberId,
                name = source.Name,
            };

        /// <summary>映射旅途日期范围与候选队列，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 QueueBand 记录。</param>
        private static QueueBand Convert(Config.QueueBand source) =>
            new QueueBand
            {
                first = source.First,
                last = source.Last,
                entries = source.Entries.Select(Convert).ToArray(),
            };

        /// <summary>映射队列中的事件标识和数量，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 QueueEntry 记录。</param>
        private static QueueEntry Convert(Config.QueueEntry source) =>
            new QueueEntry
            {
                id = source.Id,
                count = source.Count,
            };

        /// <summary>映射数值区间的上下界，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 Range 记录。</param>
        private static Range Convert(Config.Range source) =>
            new Range
            {
                min = source.Min,
                max = source.Max,
            };

        /// <summary>映射可复现开场所需的种子和事件节点，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 RecordedOpening 记录。</param>
        private static RecordedOpening Convert(Config.RecordedOpening source) =>
            new RecordedOpening
            {
                chapter = source.Chapter,
                seed = source.Seed,
                enemyModel = source.EnemyModel,
                wheelDay = source.WheelDay,
                wheelEvent = source.WheelEvent,
                wheelResource = source.WheelResource,
                wheelReward = source.WheelReward,
                battleDay = source.BattleDay,
                battleEvent = source.BattleEvent,
            };

        /// <summary>映射藏品类别、道具和属性，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 Relic 记录。</param>
        private static Relic Convert(Config.Relic source) =>
            new Relic
            {
                id = source.Id,
                kind = source.Kind,
                token = source.Token,
                name = source.Name,
                attributes = source.Attributes,
            };

        /// <summary>映射单项奖品的标识、份数和权重配置，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 Reward 记录。</param>
        private static Reward Convert(Config.Reward source) =>
            new Reward
            {
                id = source.Id,
                count = source.Count,
                rate = source.Rate ?? 0,
            };

        /// <summary>映射技能前置条件、抽取权重和效果，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 Skill 记录。</param>
        private static Skill Convert(Config.Skill source) =>
            new Skill
            {
                id = source.Id,
                groupId = source.GroupId,
                level = source.Level,
                quality = source.Quality,
                weight = source.Weight,
                unlockChapter = source.UnlockChapter,
                skillId = source.SkillId,
                recoverHp = source.RecoverHp,
                initShield = source.InitShield,
                kind = source.Kind,
                heroSource = source.HeroSource,
                iconAtlasId = source.IconAtlasId,
                badgeAtlasId = source.BadgeAtlasId,
                demonCost = source.DemonCost,
                source = source.Source,
                compose = source.Compose,
                deleteGroup = source.DeleteGroup,
                outsideSource = source.OutsideSource,
                name = source.Name,
                attributes = source.Attributes,
                skillAttributes = source.SkillAttributes,
                description = source.Description,
                upgradeDescription = source.UpgradeDescription,
                fullDescription = source.FullDescription,
                needGroup = source.NeedGroup,
                icon = source.Icon,
                badge = source.Badge,
            };

        /// <summary>映射解锁所需的章节和天数，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 StageGate 记录。</param>
        private static StageGate Convert(Config.StageGate source) =>
            new StageGate
            {
                chapter = source.Chapter,
                stage = source.Stage,
            };

        /// <summary>映射属性选项及其抽取权重，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 Stat 记录。</param>
        private static Stat Convert(Config.Stat source) =>
            new Stat
            {
                id = source.Id,
                weight = source.Weight,
                attributes = source.Attributes,
            };

        /// <summary>映射天赋培养条件和成长属性，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 Talent 记录。</param>
        private static Talent Convert(Config.Talent source) =>
            new Talent
            {
                id = source.Id,
                levels = source.Levels,
                cost = source.Cost,
                experience = source.Experience,
                type = source.Type,
                attributes = source.Attributes,
                completion = source.Completion,
                name = source.Name,
                description = source.Description,
            };

        /// <summary>映射培养里程碑的进阶与奖励，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 TalentMilestone 记录。</param>
        private static TalentMilestone Convert(Config.TalentMilestone source) =>
            new TalentMilestone
            {
                level = source.Level,
                kind = source.Kind,
                evolution = source.Evolution,
                reward = source.Reward,
                icon = source.Icon,
                name = source.Name,
                description = source.Description,
            };

        /// <summary>映射天赋阶位覆盖的等级区间，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 TalentRank 记录。</param>
        private static TalentRank Convert(Config.TalentRank source) =>
            new TalentRank
            {
                first = source.First,
                last = source.Last,
                name = source.Name,
            };

        /// <summary>映射爬塔楼层条件和宝箱奖励，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 TowerChest 记录。</param>
        private static TowerChest Convert(Config.TowerChest source) =>
            new TowerChest
            {
                tower = source.Tower,
                floors = source.Floors,
                name = source.Name,
                reward = Convert(source.Reward),
            };

        /// <summary>映射升级所附加的攻防和其他属性，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 Upgrade 记录。</param>
        private static Upgrade Convert(Config.Upgrade source) =>
            new Upgrade
            {
                id = source.Id,
                group = source.Group,
                attackUpgrade = source.AttackUpgrade,
                hpUpgrade = source.HpUpgrade,
                attr = source.Attr,
            };

        /// <summary>映射转盘偏移角与各个奖励扇区，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 WheelDefinition 记录。</param>
        private static WheelDefinition Convert(Config.WheelDefinition source) =>
            new WheelDefinition
            {
                id = source.Id,
                offsetAngle = source.OffsetAngle,
                rewards = source.Rewards.Select(Convert).ToArray(),
            };

        /// <summary>映射转盘奖励的抽取权重和扇区显示设置，供玩法层读取。</summary>
        /// <param name="source">Luban 解码得到的 WheelReward 记录。</param>
        private static WheelReward Convert(Config.WheelReward source) =>
            new WheelReward
            {
                id = source.Id,
                weight = source.Weight,
                showWeight = source.ShowWeight,
                kind = source.Kind,
                value = source.Value,
                color = source.Color,
                target = source.Target,
                label = source.Label,
                result = source.Result,
                icon = source.Icon,
                textColor = source.TextColor,
                textStyle = source.TextStyle,
            };
    }
}
