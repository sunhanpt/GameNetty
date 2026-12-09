using System;
using System.Linq;
using SkillTiming = CapybaraConfig.SkillTiming;

namespace CapybaraRebuild
{
    public sealed partial class Adventure
    {
        /// <summary>当前战斗允许的最大回合数。</summary>
        public int RoundLimit => ActiveChallenge != null && !Run.dailyLoop ? BattleBalance.ChallengeRoundLimit : Math.Max(1, Chapter.maxRound);

        /// <summary>推进一个战斗回合，结算双方行动、判定胜负并提交战报。当前阶段不是战斗时返回 null。</summary>
        public BattleRound PlayRound()
        {
            if (Phase != Phase.Battle) return null;
            Run.round++;
            var report = new BattleRound(Run.round);
            // 普攻、敌方行动等回合判定与技能触发各用一条随机序列。复现同一回合时需保留各自的取数顺序。
            var random = new SeededRandom(Run.seed, Run.stage, 500 + Run.round);
            var player = Player();
            var abilities = new BattleSkills(this, report, player, new SeededRandom(Run.seed, Run.stage, 800 + Run.round));
            int maxHp = player.Stat("HPMax");
            int effectDamage = ApplyOngoingDamage(report);
            var (damage, critical, combo) = PlayHeroTurn(report, player, maxHp, random, abilities);
            var (petHit, artifactHit) = PlayCompanionTurn(report, player);
            var (received, blocked, dodged, retaliated) = PlayEnemyTurn(report, player, random, abilities);
            string bonuses = (critical ? " 暴击" : "") + (combo ? " 连击" : "") + (effectDamage > 0 ? $" · 持续 {effectDamage}" : "") +
                (blocked > 0 ? $" · 护盾 {blocked}" : "") + (dodged > 0 ? $" · 闪避 {dodged}" : "") +
                (retaliated > 0 ? $" · 反击 {retaliated}" : "") + (petHit > 0 ? $" · 宠物 {petHit}" : "") + (artifactHit > 0 ? $" · 神器 {artifactHit}" : "");
            Record($"回合 {Run.round} · 伤害 {damage} · 承受 {received}{bonuses}");
            ResolveRoundOutcome(report, player, maxHp, random);
            foreach (var action in report.Actions) BattleStatistic.Record(Run.battleStatistics, action);
            Commit();
            return report;
        }

        /// <summary>英雄行动前，依次结算已生效的中毒、燃烧和流血，并扣减各状态剩余回合。</summary>
        /// <param name="report">按结算顺序追加动作的回合报告。</param>
        private int ApplyOngoingDamage(BattleRound report)
        {
            int effectDamage = 0;
            for (int i = 0; i < Run.enemies.Count; i++)
            {
                var enemy = Run.enemies[i];
                if (enemy.hp <= 0) continue;
                if (enemy.poisonTurns > 0)
                {
                    effectDamage += Strike(report, CombatActionKind.Poison, CombatAction.Hero, i, enemy.poison);
                    enemy.poisonTurns--;
                }
                if (enemy.burnTurns > 0)
                {
                    effectDamage += Strike(report, CombatActionKind.Burn, CombatAction.Hero, i, enemy.burn);
                    enemy.burnTurns--;
                }
                if (enemy.bleedTurns > 0)
                {
                    effectDamage += Strike(report, CombatActionKind.Bleed, CombatAction.Hero, i, enemy.bleed);
                    enemy.bleedTurns--;
                }
            }
            return effectDamage;
        }

        /// <summary>先触发回合开始技能，再按怒气选择怒斩或普攻；吸血量以本次攻击实际造成的伤害计算。</summary>
        /// <param name="report">按结算顺序追加动作的回合报告。</param>
        /// <param name="player">本次战斗采用的角色属性。</param>
        /// <param name="maxHp">生命上限。</param>
        /// <param name="random">本次结算共用的随机源。</param>
        /// <param name="abilities">参与本次结算的技能集合。</param>
        private (int damage, bool critical, bool combo) PlayHeroTurn(BattleRound report, Attributes player, int maxHp, SeededRandom random, BattleSkills abilities)
        {
            int damage = abilities.Trigger(SkillTiming.Round, -1);
            int targetIndex = Run.enemies.FindIndex(enemy => enemy.hp > 0);
            bool critical = false;
            bool combo = false;
            if (targetIndex >= 0)
            {
                var target = Run.enemies[targetIndex];
                int attack = Math.Max(1, player.Stat("Attack") - target.defense);
                int attackDamage;
                if (Run.recharge >= BattleBalance.FullRecharge)
                {
                    Run.recharge = 0;
                    attackDamage = abilities.RageStrike(targetIndex);
                    attackDamage += abilities.Trigger(SkillTiming.Rage, targetIndex);
                }
                else
                {
                    critical = Roll(random, BattleBalance.BaseCritChance + player.Get("CritRate%") + player.Get("NormalCritRate%"));
                    combo = Roll(random, player.Get("ComboRate%") + player.Get("NormalCombo%"));
                    float normal = Math.Max(0, 1 + (player.Get("NormalDamageAdd%") + player.Get("DamageAdd%")) / 100);
                    attackDamage = Strike(report, CombatActionKind.Attack, CombatAction.Hero, targetIndex,
                        Math.Max(1, (int)Math.Round(attack * normal * (critical ? BattleBalance.CritMultiplier : 1))), critical);
                    if (combo && target.hp > 0)
                        attackDamage += Strike(report, CombatActionKind.Combo, CombatAction.Hero, targetIndex,
                            Math.Max(1, (int)Math.Round(attack * (1 + player.Get("ComboDamageAdd%") / 100))));
                    IncreaseRecharge(BattleBalance.AttackRecharge);
                    attackDamage += abilities.Trigger(SkillTiming.Hit, targetIndex);
                }
                if (target.hp > 0)
                {
                    int thunder = Math.Max(0, (int)Math.Round(attack * player.Get("ThunderBaseAttack%") / 100));
                    if (thunder > 0) attackDamage += Strike(report, CombatActionKind.SkillStrike, CombatAction.Hero, targetIndex,
                        thunder, effect: CombatEffect.Lightning);
                    ApplyEffect(attack, player.Get("PoisonBaseAttack%"), BattleBalance.NormalPoisonTurns, ref target.poison, ref target.poisonTurns);
                    ApplyEffect(attack, player.Get("FireBaseAttack%"), BattleBalance.NormalBurnTurns, ref target.burn, ref target.burnTurns);
                    ApplyEffect(attack, player.Get("BleedBaseAttack%"), BattleBalance.NormalBleedTurns, ref target.bleed, ref target.bleedTurns);
                }
                float leech = Math.Clamp(player.Get("VampireRate%"), 0, 100);
                Heal(report, maxHp, (int)Math.Round(attackDamage * leech / 100));
                damage += attackDamage;
            }
            return (damage, critical, combo);
        }

        /// <summary>结算伙伴在本回合的行动，并把结果追加到回合记录。</summary>
        /// <param name="report">按结算顺序追加动作的回合报告。</param>
        /// <param name="player">本次战斗采用的角色属性。</param>
        private (int petHit, int artifactHit) PlayCompanionTurn(BattleRound report, Attributes player)
        {
            int petHit = 0;
            int petDamage = PetDamage;
            if (petDamage > 0 && Run.round % BattleBalance.PetRoundInterval == 0)
            {
                int petTarget = Run.enemies.FindIndex(enemy => enemy.hp > 0);
                if (petTarget >= 0)
                    petHit = Strike(report, CombatActionKind.PetStrike, CombatAction.Pet, petTarget,
                        Math.Max(1, (int)Math.Round(petDamage * (1 + player.Get("PetDamageAdd%") / 100)) - Run.enemies[petTarget].defense));
            }

            int artifactHit = 0;
            if (Run.round % BattleBalance.ArtifactRoundInterval == 0 && player.Get("ArtifactPower") > 0)
            {
                int artifactTarget = Run.enemies.FindIndex(enemy => enemy.hp > 0);
                if (artifactTarget >= 0)
                    artifactHit = Strike(report, CombatActionKind.ArtifactStrike, CombatAction.Artifact, artifactTarget,
                        (int)Math.Round(player.Get("ArtifactPower")));
            }
            return (petHit, artifactHit);
        }

        /// <summary>按敌人列表依次行动，先处理控制与闪避，再抵扣护盾和生命；英雄存活时才有机会反击。</summary>
        /// <param name="report">按结算顺序追加动作的回合报告。</param>
        /// <param name="player">本次战斗采用的角色属性。</param>
        /// <param name="random">本次结算共用的随机源。</param>
        /// <param name="abilities">参与本次结算的技能集合。</param>
        private (int received, int blocked, int dodged, int retaliated) PlayEnemyTurn(BattleRound report, Attributes player, SeededRandom random, BattleSkills abilities)
        {
            int received = 0, blocked = 0, dodged = 0, retaliated = 0;
            float reduction = Math.Clamp(player.Get("GlobalDamageReduction%") + player.Get("DamageReduction%"), 0, BattleBalance.DamageReductionLimit);
            for (int i = 0; i < Run.enemies.Count; i++)
            {
                var enemy = Run.enemies[i];
                if (enemy.hp <= 0) continue;
                if (enemy.stunTurns > 0) { enemy.stunTurns--; continue; }
                if (Roll(random, player.Get("Miss%")))
                {
                    dodged++;
                    report.Add(CombatActionKind.Dodge, i, CombatAction.Hero, 0, Run.hp);
                    continue;
                }
                int incoming = Math.Max(1, (int)Math.Round((enemy.attack - player.Stat("Defence")) * (1 - reduction / 100)));
                int absorbed = Math.Min(Run.shield, incoming);
                Run.shield -= absorbed;
                blocked += absorbed;
                int lost = Math.Min(Run.hp, incoming - absorbed);
                received += lost;
                Run.hp -= lost;
                report.Add(CombatActionKind.EnemyAttack, i, CombatAction.Hero, lost, Run.hp, absorbed);
                if (Run.hp == 0) break;
                if (Roll(random, player.Get("Revenge%")))
                {
                    retaliated += Strike(report, CombatActionKind.Counter, CombatAction.Hero, i,
                        Math.Max(1, (int)Math.Round((player.Stat("Attack") - enemy.defense) * (1 + player.Get("RevengeDamageAdd%") / 100))));
                    retaliated += abilities.Trigger(SkillTiming.Counter, i);
                }
            }
            return (received, blocked, dodged, retaliated);
        }

        /// <summary>优先处理清波和下一波，再处理胜利、复活或失败；这里只推进本回合对应的一种结果。</summary>
        /// <param name="report">按结算顺序追加动作的回合报告。</param>
        /// <param name="player">本次战斗采用的角色属性。</param>
        /// <param name="maxHp">生命上限。</param>
        /// <param name="random">本次结算共用的随机源。</param>
        private void ResolveRoundOutcome(BattleRound report, Attributes player, int maxHp, SeededRandom random)
        {
            bool waveCleared = Run.enemies.All(enemy => enemy.hp == 0);
            if (waveCleared && Run.pendingWaves.Count > 0)
            {
                if (Run.round >= RoundLimit)
                {
                    Record("超过回合上限。");
                    End(false);
                    report.Outcome = BattleRoundOutcome.Defeat;
                }
                else
                {
                    var next = data.monsters.GetById(Run.pendingWaves[0]);
                    Run.pendingWaves.RemoveAt(0);
                    Run.waveIndex++;
                    LoadWave(next, Run.eventKind - 2);
                    Record($"第 {Run.waveIndex + 1} 波敌人登场。");
                    report.Outcome = BattleRoundOutcome.NextWave;
                }
            }
            else if (waveCleared)
            {
                var ranges = ActiveChallenge == null ? Chapter.gold : Array.Empty<Range>();
                var range = ranges.Length > 0 ? ranges[Math.Min(ranges.Length - 1, Run.eventKind - 3)] : null;
                var reward = Run.pendingBattleReward?.day == Run.stage && Run.stage > 0 ? Run.pendingBattleReward : null;
                if (reward != null)
                {
                    Run.battleRewards.Add(reward);
                    Run.pendingBattleReward = null;
                }
                Run.gold += reward?.gold ?? (range == null ? BattleBalance.FallbackGold : range.min + random.Next(Math.Max(1, range.max - range.min + 1)));
                Heal(report, maxHp, maxHp / BattleBalance.VictoryHealDivisor);
                Record("战斗胜利。");
                if (ActiveChallenge is Challenge configured && configured.firstSkill > 0)
                {
                    int offer = configured.waves[Run.stage - 1].afterSkill;
                    if (offer > 0) StartChallengeOffer(offer, SkillOfferOrigin.Event);
                }
                else GrantExperience(reward?.experience ?? (BattleBalance.FallbackExperience + BattleBalance.ExperiencePerTier * (Run.eventKind - 3)));
                if (Phase != Phase.Skill) FinishStage();
                report.Outcome = BattleRoundOutcome.Victory;
            }
            else if (Run.hp == 0 && !Run.revived && Run.round < RoundLimit && player.Get("ReviveHpRate%") > 0)
            {
                Run.revived = true;
                Run.hp = Math.Max(1, maxHp * (int)Math.Round(player.Get("ReviveHpRate%")) / 100);
                report.Add(CombatActionKind.Revive, CombatAction.Hero, CombatAction.Hero, Run.hp, Run.hp);
                Record("恢复意识，继续战斗。");
            }
            else if (Run.hp == 0 || Run.round >= RoundLimit)
            {
                Record(Run.hp == 0 ? "生命耗尽。" : "超过回合上限。");
                End(false);
                report.Outcome = BattleRoundOutcome.Defeat;
            }
        }

        /// <summary>使用本局的随机源判定触发概率。</summary>
        /// <param name="random">本次结算共用的随机源。</param>
        /// <param name="chance">百分数概率，100 表示必定命中这次判定。</param>
        private static bool Roll(SeededRandom random, float chance) =>
            chance > 0 && random.Next(10000) < Math.Clamp(chance, 0, 100) * 100;

        /// <summary>从敌人当前生命中扣除实际伤害，战报记录扣血后的生命值，避免过量伤害计入统计。</summary>
        /// <param name="report">按结算顺序追加动作的回合报告。</param>
        /// <param name="kind">决定本次处理分支的类别。</param>
        /// <param name="source">发动动作的战斗编号。</param>
        /// <param name="target">当前敌方阵容中的目标索引。</param>
        /// <param name="amount">本次增加、扣除或显示的数值。</param>
        /// <param name="critical">此次动作是否暴击。</param>
        /// <param name="effect">本次动作关联的效果。</param>
        /// <param name="skillId">玩法配置中的技能标识。</param>
        private int Strike(BattleRound report, CombatActionKind kind, int source, int target, int amount, bool critical = false,
            CombatEffect effect = CombatEffect.None, int skillId = 0)
        {
            var enemy = Run.enemies[target];
            int dealt = Math.Min(enemy.hp, amount);
            enemy.hp -= dealt;
            if (dealt > 0) report.Add(kind, source, target, dealt, enemy.hp, critical: critical, effect: effect, skillId: skillId);
            return dealt;
        }

        /// <summary>恢复生命并记录这次治疗的实际效果。</summary>
        /// <param name="report">按结算顺序追加动作的回合报告。</param>
        /// <param name="maxHp">生命上限。</param>
        /// <param name="amount">本次增加、扣除或显示的数值。</param>
        /// <param name="skillId">玩法配置中的技能标识。</param>
        private void Heal(BattleRound report, int maxHp, int amount, int skillId = 0)
        {
            int previous = Run.hp;
            if (amount > 0) amount = Math.Max(0, (int)Math.Round(amount * (1 + Player().Get("RecoverAdd%") / 100)));
            Run.hp = Math.Min(maxHp, previous + amount);
            if (Run.hp != previous) report.Add(CombatActionKind.Heal, CombatAction.Hero, CombatAction.Hero, Run.hp - previous, Run.hp, skillId: skillId);
        }

        /// <summary>将总伤害倍率按持续回合均摊并取整；同类状态仍生效时保留原伤害和剩余回合。</summary>
        /// <param name="attack">参与结算或展示的攻击参数。</param>
        /// <param name="percent">以百分数表示的比例。</param>
        /// <param name="duration">该状态的持续回合数，供计算每回合伤害。</param>
        /// <param name="damage">状态生效时写入的每回合伤害。</param>
        /// <param name="turns">当前剩余回合数；已有同类状态时保留现有值。</param>
        private static void ApplyEffect(int attack, float percent, int duration, ref int damage, ref int turns)
        {
            if (percent <= 0 || turns > 0) return;
            damage = Math.Max(1, (int)Math.Round(attack * percent / (100 * duration)));
            turns = duration;
        }
    }
}
