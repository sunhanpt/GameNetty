using System;
using System.Collections.Generic;
using System.Linq;

namespace CapybaraRebuild
{
    public sealed partial class Adventure
    {
        /// <summary>当前遭遇是否使用预设的开场记录。</summary>
        public bool IsRecordedEncounter => Run?.replayOpening == true && Run.stage == data.recordedOpening?.battleDay;
        /// <summary>查询成员配置对应的场景模型。</summary>
        /// <param name="id">目标条目的标识。</param>
        public int MemberModel(int id) => members.TryGetValue(id, out var member) ? member.modelId : 0;

        /// <summary>获取指定敌人使用的模型标识。</summary>
        /// <param name="enemy">参与本次处理的敌方单位。</param>
        /// <param name="index">目标条目在当前序列中的位置。</param>
        public int EnemyModel(Fighter enemy, int index)
        {
            var member = EnemyMember(enemy, index);
            if (member != null) return member.modelId;
            return index == 0 && Run.legacyQueue && Run.stage == data.recordedOpening.battleDay && Run.chapter == data.recordedOpening.chapter ? data.recordedOpening.enemyModel : 0;
        }

        /// <summary>查找敌方单位对应的成员定义。</summary>
        /// <param name="enemy">参与本次处理的敌方单位。</param>
        /// <param name="index">目标条目在当前序列中的位置。</param>
        internal Member EnemyMember(Fighter enemy, int index)
        {
            if (members.TryGetValue(enemy.memberId, out var member)) return member;
            // Old battle saves may only have the formation and list order.
            if (!Run.dailyLoop && ActiveChallenge is Challenge challenge)
            {
                var wave = challenge.waves[Run.stage - 1];
                return index < wave.members.Length && members.TryGetValue(wave.members[index], out member) ? member : null;
            }
            var formation = data.monsters.ById(Run.monsterId);
            if (formation != null && formation.members.Length == Run.enemies.Count)
            {
                int memberIndex = enemy.slot > 0 && formation.slots != null ? Array.IndexOf(formation.slots, enemy.slot) : index;
                if (memberIndex >= 0 && memberIndex < formation.members.Length)
                    members.TryGetValue(formation.members[memberIndex], out member);
            }
            return member;
        }

        /// <summary>建立本场战斗的敌人、波次与奖励状态。</summary>
        /// <param name="kind">决定本次处理分支的类别。</param>
        private void BeginBattle(int kind)
        {
            int difficulty = 1 + Chapter.difficultStage.Count(boundary => Run.stage > boundary);
            int seed = new SeededRandom(Run.seed, Run.stage, 15).Next(int.MaxValue);
            var random = new OriginalRandom(seed);
            var waves = new List<Monster>();
            if (!IsRecordedEncounter && resources.TryGetValue(Run.resourceId, out var resource) && resource.battleGroups != null)
            {
                foreach (int group in resource.battleGroups)
                {
                    int waveSeed = resource.multiWave ? random.NextInt() : seed;
                    if (group <= 0) continue;
                    var candidates = data.monsters.InGroup(group).Where(row => row.difficult == difficulty &&
                        FormationMembers(row).Any()).ToArray();
                    if (candidates.Length > 0) waves.Add(candidates[new OriginalRandom(waveSeed).Range(0, candidates.Length)]);
                }
            }
            if (waves.Count == 0) waves.Add(ChooseChapterFormation(kind, difficulty, seed));
            Run.pendingBattleReward = PlanBattleReward(kind, waves, random);
            Run.pendingWaves.Clear();
            Run.pendingWaves.AddRange(waves.Skip(1).Select(wave => wave.id));
            Run.waveIndex = 0;
            LoadWave(waves[0], kind);
            Run.round = 0;
            Run.battleStatistics.Clear();
            ResetBattleBonuses();
            Run.phase = Phase.Battle;
        }

        /// <summary>根据章节和遭遇条件选择敌方阵容。</summary>
        /// <param name="kind">决定本次处理分支的类别。</param>
        /// <param name="difficulty">当前关卡的难度。</param>
        /// <param name="seed">用于复现随机序列的种子。</param>
        private Monster ChooseChapterFormation(int kind, int difficulty, int seed)
        {
            var groups = Chapter.monsterGroup;
            var pool = data.monsters.WhereGroup(group => groups.Contains(group)).Where(row => row.battleType == kind &&
                FormationMembers(row).Any()).ToArray();
            if (pool.Length == 0 && Run.dailyLoop)
                pool = data.monsters.WhereGroup(group => data.dailyRoute[0].monsterGroup.Contains(group)).Where(row =>
                    row.battleType == kind && FormationMembers(row).Any()).ToArray();
            if (pool.Length == 0) throw new InvalidOperationException($"Chapter {Run.chapter} has no formations of battle type {kind}.");
            if (kind != 3)
            {
                int nearest = pool.Min(row => Math.Abs(difficulty - row.difficult));
                pool = pool.Where(row => Math.Abs(difficulty - row.difficult) == nearest).ToArray();
            }
            if (IsRecordedEncounter)
            {
                var recorded = pool.FirstOrDefault(row => row.members.Length == 1 && MemberModel(row.members[0]) == data.recordedOpening.enemyModel);
                if (recorded != null) return recorded;
            }
            return pool[new OriginalRandom(seed).Range(0, pool.Length)];
        }

        /// <summary>解析阵容中的成员及站位。</summary>
        /// <param name="formation">敌方阵容配置。</param>
        private IEnumerable<int> FormationMembers(Monster formation) => formation.members.Where((id, index) =>
            (formation.slots != null && index < formation.slots.Length ? formation.slots[index] <= 5 : index < 5) &&
            members.ContainsKey(id));

        /// <summary>为本次遭遇生成待结算奖励。</summary>
        /// <param name="kind">决定本次处理分支的类别。</param>
        /// <param name="waves">需要安排的敌方波次。</param>
        /// <param name="random">本次结算共用的随机源。</param>
        private BattleReward PlanBattleReward(int kind, List<Monster> waves, OriginalRandom random)
        {
            double rate = Math.Max(0, 1 + Player().Get("ExpAddRate%") / 100d);
            int experience = 0;
            foreach (var wave in waves)
                foreach (int id in FormationMembers(wave))
                {
                    var range = members.GetById(id).dropExp;
                    if (range == null || range.Length == 0) continue;
                    int roll = random.Range(range[0], range[range.Length > 1 ? 1 : 0] + 1);
                    experience += (int)(roll * rate);
                }
            var ranges = Chapter.gold;
            var coins = ranges.Length > 0 ? ranges[Math.Min(ranges.Length - 1, kind - 1)] : null;
            int gold = coins == null ? 0 : coins.min + new SeededRandom(Run.seed, Run.stage, 16).Next(Math.Max(1, coins.max - coins.min + 1));
            return new BattleReward { day = Run.stage, gold = gold, experience = experience };
        }

        /// <summary>将指定波次的敌人装入当前战斗。</summary>
        /// <param name="encounter">本次遭遇的参数。</param>
        /// <param name="kind">决定本次处理分支的类别。</param>
        private void LoadWave(Monster encounter, int kind)
        {
            var chapter = Chapter;
            Run.enemies.Clear();
            Run.monsterId = encounter.id;
            // ChapterController.GetStageAttributesUpgrade indexes the group's ordered rows by stage.
            var upgrades = data.upgrades.Where(r => r.group == chapter.stageUpgradeGroup).ToArray();
            int growth = Math.Max(0, Run.stage - upgrades.Length);
            var upgrade = Run.stage > 0 && upgrades.Length > 0 ? upgrades[Math.Min(Run.stage, upgrades.Length) - 1] : null;
            string battleAttributes = encounter.battleType switch
            {
                1 => chapter.normalBattleAttr,
                2 => chapter.eliteBattleAttr,
                3 => chapter.bossBattleAttr,
                4 => chapter.npcBattleAttr,
                _ => null
            };
            if (Run.dailyLoop)
            {
                var daily = ActiveChallenge;
                battleAttributes = encounter.battleType switch
                {
                    1 => daily.normalBattleAttr,
                    2 => daily.eliteBattleAttr,
                    3 => daily.bossBattleAttr,
                    _ => battleAttributes
                };
            }
            var retry = Run.dailyLoop ? null : data.enemyRetry;
            int threshold = retry?.thresholds != null && chapter.id <= retry.thresholds.Length ? retry.thresholds[chapter.id - 1] : 0;
            int attempts = threshold > 0 ? Math.Max(1, ProgressForChapter(chapter.id).attempts) : 1;
            int retryStacks = threshold > 0 ? Math.Min(retry.maximum, Math.Max(0, attempts - threshold + 1)) : 0;
            for (int i = 0; i < encounter.members.Length; i++)
            {
                if (encounter.slots != null && i < encounter.slots.Length ? encounter.slots[i] > 5 : i >= 5) continue;
                int id = encounter.members[i];
                if (!members.TryGetValue(id, out var member)) continue;
                var a = new Attributes();
                a.Add(member.attributes);
                a.ConvertEnemyBase();
                a.Add(Run.dailyLoop ? ActiveChallenge.attributes : chapter.attributes);
                a.ConvertEnemyBase();
                a.Add(battleAttributes);
                a.ConvertEnemyBase();
                if (upgrade != null)
                {
                    int attack = (int)(upgrade.attackUpgrade * Math.Pow(BattleBalance.AttackGrowth, growth));
                    int hpMax = (int)(upgrade.hpUpgrade * Math.Pow(BattleBalance.HpGrowth, growth));
                    a.Add($"Attack%={attack}|HPMax%={hpMax}");
                }
                a.ConvertEnemyBase();
                for (int retryStack = 0; retryStack < retryStacks; retryStack++) a.Add(retry.attributes);
                if (retryStacks > 0) a.ConvertEnemyBase();
                int hp = Math.Max(1, a.EnemyStat("HPMax"));
                int slot = encounter.slots != null && i < encounter.slots.Length ? encounter.slots[i] : 0;
                Run.enemies.Add(new Fighter
                {
                    memberId = id,
                    slot = slot,
                    name = member.name,
                    hp = hp,
                    maxHp = hp,
                    attack = Math.Max(1, a.EnemyStat("Attack")),
                    defense = a.EnemyStat("Defence")
                });
            }
            if (Run.enemies.Count == 0) throw new InvalidOperationException("Encounter has no resolved combat members.");
        }
    }
}
