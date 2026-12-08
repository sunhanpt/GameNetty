using System.Linq;
using Luban;
using Config = CapybaraConfig;

namespace CapybaraRebuild
{
    /// <summary>把 Luban 生成类型映射为玩法可读的数据。单例数值直接读取，多行表保留索引和解码函数。</summary>
    internal static class AdventureConfigMapping
    {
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

        private static int[] ReadInts(ByteBuf buffer)
        {
            var values = new int[buffer.ReadSize()];
            for (int i = 0; i < values.Length; i++) values[i] = buffer.ReadInt();
            return values;
        }

        private static ActivityReward Convert(Config.ActivityReward source) =>
            new ActivityReward
            {
                id = source.Id,
                threshold = source.Threshold,
                prizes = source.Prizes.Select(Convert).ToArray(),
            };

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

        private static CampGift Convert(Config.CampGift source) =>
            new CampGift
            {
                id = source.Id,
                type = source.Type,
                chapter = source.Chapter ?? 0,
                rewards = source.Rewards.Select(Convert).ToArray(),
            };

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

        private static Drop Convert(Config.Drop source) =>
            new Drop
            {
                id = source.Id,
                rewards = source.Rewards.Select(Convert).ToArray(),
            };

        private static EnemyNumberAttributes Convert(Config.EnemyNumberAttributes source) =>
            new EnemyNumberAttributes
            {
                count = source.Count,
                normalAttr = source.NormalAttr,
                eliteAttr = source.EliteAttr,
                bossAttr = source.BossAttr,
            };

        private static EnemyRetry Convert(Config.EnemyRetry source) =>
            new EnemyRetry
            {
                attributes = source.Attributes,
                thresholds = source.Thresholds,
                maximum = source.Maximum,
            };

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

        private static EventType Convert(Config.EventType source) =>
            new EventType
            {
                id = source.Id,
                kind = source.Kind,
                resources = source.Resources,
            };

        private static Experience Convert(Config.Experience source) =>
            new Experience
            {
                id = source.Id,
                lv = source.Lv,
                groupId = source.GroupId,
                expToNext = source.ExpToNext,
            };

        private static Gear Convert(Config.Gear source) =>
            new Gear
            {
                id = source.Id,
                name = source.Name,
                attributes = source.Attributes,
            };

        private static Item Convert(Config.Item source) =>
            new Item
            {
                id = source.Id,
                name = source.Name,
            };

        private static JourneyEventModels Convert(Config.JourneyEventModels source) =>
            new JourneyEventModels
            {
                columns = source.Columns,
                rows = source.Rows,
                bindings = source.Bindings.Select(Convert).ToArray(),
                models = source.Models.Select(Convert).ToArray(),
                seaMapIds = source.SeaMapIds,
            };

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

        private static JourneyModelBinding Convert(Config.JourneyModelBinding source) =>
            new JourneyModelBinding
            {
                resourceId = source.ResourceId,
                modelId = source.ModelId,
            };

        private static JourneyModelBounds Convert(Config.JourneyModelBounds source) =>
            source == null ? null : new JourneyModelBounds
            {
                x = source.X,
                y = source.Y,
                width = source.Width,
                height = source.Height,
            };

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

        private static OfflineJourneyStops Convert(Config.OfflineJourneyStops source) =>
            new OfflineJourneyStops
            {
                minimumChapterDays = source.MinimumChapterDays,
                firstDay = source.FirstDay,
                lastDayPercent = source.LastDayPercent,
                fishingMaps = source.FishingMaps,
            };

        private static Pet Convert(Config.Pet source) =>
            new Pet
            {
                id = source.Id,
                memberId = source.MemberId,
                name = source.Name,
            };

        private static QueueBand Convert(Config.QueueBand source) =>
            new QueueBand
            {
                first = source.First,
                last = source.Last,
                entries = source.Entries.Select(Convert).ToArray(),
            };

        private static QueueEntry Convert(Config.QueueEntry source) =>
            new QueueEntry
            {
                id = source.Id,
                count = source.Count,
            };

        private static Range Convert(Config.Range source) =>
            new Range
            {
                min = source.Min,
                max = source.Max,
            };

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

        private static Relic Convert(Config.Relic source) =>
            new Relic
            {
                id = source.Id,
                kind = source.Kind,
                token = source.Token,
                name = source.Name,
                attributes = source.Attributes,
            };

        private static Reward Convert(Config.Reward source) =>
            new Reward
            {
                id = source.Id,
                count = source.Count,
                rate = source.Rate ?? 0,
            };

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

        private static StageGate Convert(Config.StageGate source) =>
            new StageGate
            {
                chapter = source.Chapter,
                stage = source.Stage,
            };

        private static Stat Convert(Config.Stat source) =>
            new Stat
            {
                id = source.Id,
                weight = source.Weight,
                attributes = source.Attributes,
            };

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

        private static TalentRank Convert(Config.TalentRank source) =>
            new TalentRank
            {
                first = source.First,
                last = source.Last,
                name = source.Name,
            };

        private static TowerChest Convert(Config.TowerChest source) =>
            new TowerChest
            {
                tower = source.Tower,
                floors = source.Floors,
                name = source.Name,
                reward = Convert(source.Reward),
            };

        private static Upgrade Convert(Config.Upgrade source) =>
            new Upgrade
            {
                id = source.Id,
                group = source.Group,
                attackUpgrade = source.AttackUpgrade,
                hpUpgrade = source.HpUpgrade,
                attr = source.Attr,
            };

        private static WheelDefinition Convert(Config.WheelDefinition source) =>
            new WheelDefinition
            {
                id = source.Id,
                offsetAngle = source.OffsetAngle,
                rewards = source.Rewards.Select(Convert).ToArray(),
            };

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
