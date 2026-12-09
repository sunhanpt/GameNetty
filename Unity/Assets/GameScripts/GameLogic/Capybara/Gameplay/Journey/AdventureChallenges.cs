using System;
using System.Collections.Generic;
using System.Linq;

namespace CapybaraRebuild
{
    public sealed partial class Adventure
    {
        /// <summary>当前每日挑战是否满足结算条件。</summary>
        public bool CanSettleDaily => Run?.dailyLoop == true && Phase == Phase.Trail && Run.stage >= ActiveChallenge.rewardStage.Last();
        /// <summary>根据当日进度结算每日挑战。</summary>
        public void SettleDaily()
        {
            if (!CanSettleDaily) return;
            End(true);
            Commit();
        }

        /// <summary>获取挑战入口的展示名称。</summary>
        /// <param name="mode">玩法或运行模式。</param>
        public static string ChallengeName(int mode)
        {
            switch (mode)
            {
                case 1: return "试炼之塔";
                case 2: return "资源副本";
                case 3: return "困难章节";
                case 4: return "肉鸽秘境";
                case 5: return "首领试炼";
                case 6: return "每日远征";
                case 8: return "赛季副本";
                default: return "";
            }
        }

        /// <summary>收集指定挑战入口可显示的关卡。</summary>
        /// <param name="mode">玩法或运行模式。</param>
        public IEnumerable<Challenge> ChallengeChoices(int mode) =>
            ChallengeChoiceIds(mode).Select(id => challenges.GetByGroupAndId(mode, id));

        /// <summary>用挑战索引摘要和角色通关进度筛选可选 ID，让列表筛选先于完整波次解码。</summary>
        /// <param name="mode">玩法或运行模式。</param>
        private IEnumerable<int> ChallengeChoiceIds(int mode)
        {
            if (mode == 3)
            {
                var cleared = Progress(mode, 0)?.clearedLevels;
                return data.challengeHeaders.Where(c => c.Mode == mode && cleared?.Contains(c.Id) != true)
                    .OrderBy(c => c.Level).Take(1).Select(c => c.Id);
            }
            if (mode == 6)
            {
                var daily = data.challengeHeaders.Where(c => c.Mode == mode).OrderBy(c => c.Id).ToArray();
                if (daily.Length == 0 || Profile.lastDailyClaim == DayKey) return Array.Empty<int>();
                return new[] { daily[(int)(localDate().Date.Ticks / TimeSpan.TicksPerDay % daily.Length)].Id };
            }
            return data.challengeHeaders.Where(c => c.Mode == mode).GroupBy(c => c.Track).OrderBy(g => g.Key)
                .SelectMany(g => g.OrderBy(c => c.Level).ThenBy(c => c.Id).Skip(Progress(mode, g.Key)?.wins ?? 0).Take(1))
                .Select(c => c.Id);
        }

        /// <summary>查询当前挑战线路的已保存进度。</summary>
        /// <param name="mode">玩法或运行模式。</param>
        /// <param name="track">挑战所属的线路。</param>
        private ChallengeProgress Progress(int mode, int track) =>
            Profile.challenges.FirstOrDefault(c => c.mode == mode && c.track == track);

        /// <summary>计算当日剩余的副本挑战次数。</summary>
        /// <param name="challenge">当前挑战关卡的配置。</param>
        public int RemainingDungeonTickets(Challenge challenge)
        {
            if (string.CompareOrdinal(DayKey, Profile.dungeonTicketDate) > 0) return challenge.ticketLimit;
            int used = Profile.dungeonTicketsUsed?.Find(entry => entry.id == challenge.ticketId)?.count ?? 0;
            return Math.Max(0, challenge.ticketLimit - used);
        }

        /// <summary>检查挑战解锁条件及入场消耗。</summary>
        /// <param name="challenge">当前挑战关卡的配置。</param>
        public bool CanStartChallenge(Challenge challenge) => Run == null && challenge != null &&
            Profile.highest >= challenge.unlock && Profile.stamina >= challenge.fee &&
            (challenge.ticketId == 0 || RemainingDungeonTickets(challenge) > 0) &&
            ChallengeChoiceIds(challenge.mode).Contains(challenge.id);

        /// <summary>校验入场条件并启动挑战。</summary>
        /// <param name="mode">玩法或运行模式。</param>
        /// <param name="id">目标条目的标识。</param>
        /// <param name="seed">用于复现随机序列的种子。</param>
        public bool StartChallenge(int mode, int id, int seed)
        {
            if (!challenges.TryGetValue((mode, id), out var challenge) || !CanStartChallenge(challenge)) return false;
            if (challenge.ticketId != 0)
            {
                Profile.dungeonTicketsUsed ??= new List<Reward>();
                if (string.CompareOrdinal(DayKey, Profile.dungeonTicketDate) > 0)
                {
                    Profile.dungeonTicketDate = DayKey;
                    Profile.dungeonTicketsUsed.Clear();
                }
                AddReward(Profile.dungeonTicketsUsed, new Reward { id = challenge.ticketId, count = 1 });
            }
            Profile.stamina -= challenge.fee;
            BeginChallenge(challenge, seed);
            Commit();
            return true;
        }

        /// <summary>根据挑战配置建立本局状态。</summary>
        /// <param name="challenge">当前挑战关卡的配置。</param>
        /// <param name="seed">用于复现随机序列的种子。</param>
        private void BeginChallenge(Challenge challenge, int seed)
        {
            int mode = challenge.mode;
            Save.run = new Run { chapter = 1, seed = seed, challengeMode = mode, challengeId = challenge.id, phase = Phase.Trail };
            if (mode == 6)
            {
                Run.dailyDate = DayKey;
                Run.dailyLoop = true;
                Run.eventQueue = BuildQueue(Chapter, seed);
            }
            Run.hp = Player().Stat("HPMax");
            Record("开始" + challenge.name + "。");
            if (challenge.firstSkill > 0) StartChallengeOffer(challenge.firstSkill, SkillOfferOrigin.Begin);
            else if (mode >= 3) PrepareSkill(SkillOfferOrigin.Begin);
        }

        /// <summary>用当前挑战配置准备战斗。</summary>
        /// <param name="challenge">当前挑战关卡的配置。</param>
        private void StartChallengeBattle(Challenge challenge)
        {
            var wave = challenge.waves[Run.stage - 1];
            Run.eventId = wave.eventId;
            Run.challengeOptionType = 0;
            Run.challengeBoxOpened = false;
            var random = new SeededRandom(Run.seed, Run.stage, challenge.id);
            if (wave.options?.Length > 0)
            {
                var option = random.Weighted(wave.options, row => row.weight);
                Run.resourceId = option.id;
                Run.challengeOptionType = option.type;
                Run.eventKind = 6;
                Run.enemies.Clear();
                Record(option.type == 1 ? "遇见天使。" : option.type == 2 ? "遇见恶魔。" : "发现宝箱。");
                int count = option.type == 3 ? Math.Max(1, JourneyBalance.BaseSkillChoices - (int)Player().Get("SelectSkillCountCap")) : 1;
                if (!PrepareSkill(SkillOfferOrigin.Event, option.buildId, count))
                {
                    if (option.type == 1) HealAtAngel();
                    Run.challengeOptionType = 0;
                    FinishStage();
                }
                return;
            }
            Run.eventKind = Run.stage == challenge.waves.Length ? 5 : 3;
            Run.monsterId = challenge.id;
            Run.resourceId = 0;
            Monster formation = null;
            if (wave.groups?.Length > 0)
            {
                var pool = data.monsters.InGroup(wave.groups[random.Next(wave.groups.Length)]).ToArray();
                formation = pool[random.Next(pool.Length)];
                Run.monsterId = formation.id;
                Run.eventKind = 2 + formation.battleType;
            }
            Run.round = 0;
            Run.waveIndex = 0;
            Run.pendingWaves.Clear();
            Run.battleStatistics.Clear();
            Run.enemies.Clear();
            var ids = formation?.members ?? wave.members;
            for (int index = 0; index < ids.Length; index++)
            {
                int id = ids[index];
                if (!members.TryGetValue(id, out var member)) continue;
                var a = new Attributes();
                a.Add(member.attributes);
                if (formation != null)
                {
                    a.ConvertEnemyBase();
                    a.Add(challenge.attributes);
                    a.ConvertEnemyBase();
                }
                a.Add(wave.attrs);
                a.ConvertEnemyBase();
                if (!string.IsNullOrEmpty(wave.growth))
                {
                    a.Add(wave.growth);
                    a.ConvertEnemyBase();
                }
                if (challenge.mode == 4)
                    for (int cleared = 1; cleared < Run.stage; cleared++)
                    {
                        a.Add(data.rogueWaveGrowth);
                        a.ConvertEnemyBase();
                    }
                int[] rates = null;
                if ((challenge.mode == 3 || (challenge.mode == 2 && formation != null)) && member.roleType is >= 3 and <= 5)
                {
                    int count = ids.Count(other => members.GetById(other).roleType == member.roleType);
                    var scale = data.enemyNumberAttributes.First(row => row.count == count);
                    rates = member.roleType == 3 ? scale.normalAttr : member.roleType == 4 ? scale.eliteAttr : scale.bossAttr;
                }
                int maxHp = Math.Max(1, a.EnemyStat("HPMax", (rates?[0] ?? 10000) / 10000d));
                int attack = Math.Max(1, a.EnemyStat("Attack", (rates?[1] ?? 10000) / 10000d));
                int defense = a.EnemyStat("Defence");
                if (challenge.mode == 5 || challenge.mode == 6)
                {
                    // Local boss practice and old three-fight daily saves use their existing difficulty.
                    float progress = Math.Min(BattleBalance.PracticeLevelGrowthCap, (challenge.level - 1) * BattleBalance.PracticeLevelGrowth) + Math.Min(BattleBalance.PracticeStageGrowthCap, (Run.stage - 1) * BattleBalance.PracticeStageGrowth);
                    maxHp = (int)Math.Round(Math.Clamp(maxHp, BattleBalance.PracticeMinHp, BattleBalance.PracticeMaxHp) * (1 + progress));
                    attack = (int)Math.Round(Math.Clamp(attack, BattleBalance.PracticeMinAttack, BattleBalance.PracticeMaxAttack) * (1 + progress));
                    defense = Math.Min(defense, BattleBalance.PracticeMaxDefence);
                }
                Run.enemies.Add(new Fighter
                {
                    memberId = id,
                    slot = formation?.slots[index] ?? 0,
                    name = member.name,
                    hp = maxHp,
                    maxHp = maxHp,
                    attack = attack,
                    defense = defense
                });
            }
            ResetBattleBonuses();
            Run.phase = Phase.Battle;
            Record($"第 {Run.stage} / {challenge.waves.Length} 场战斗。");
        }
    }
}
