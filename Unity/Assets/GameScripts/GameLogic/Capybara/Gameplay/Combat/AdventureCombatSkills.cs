using System;
using System.Linq;
using Definition = CapybaraConfig.BattleEffectDefinition;
using SkillRule = CapybaraConfig.BattleSkillRule;
using SkillTarget = CapybaraConfig.SkillTarget;
using SkillTiming = CapybaraConfig.SkillTiming;

namespace CapybaraRebuild
{
    public sealed partial class Adventure
    {
        internal float RageFill => (float)Run.recharge / BattleBalance.FullRecharge;

        private void ResetBattleBonuses()
        {
            Run.recharge = 0;
            Run.shield = Run.skills.Sum(id => Math.Max(0, skills.GetById(id).initShield)) * Player().Stat("HPMax") / 100;
        }

        private void IncreaseRecharge(int amount)
        {
            Run.recharge = Math.Min(BattleBalance.FullRecharge, Math.Max(0, Run.recharge) + amount);
        }

        /// <summary>一次战斗回合的技能执行上下文。各触发点共享属性、技能随机序列和动作战报。</summary>
        private readonly struct BattleSkills
        {
            private readonly Adventure game;
            private readonly BattleRound report;
            private readonly Attributes player;
            private readonly SeededRandom random;
            private Run Run => game.Run;
            private CapybaraConfig.BattleBalance Balance => game.BattleBalance;

            internal BattleSkills(Adventure game, BattleRound report, Attributes player, SeededRandom random)
            {
                this.game = game;
                this.report = report;
                this.player = player;
                this.random = random;
            }

            internal int RageStrike(int target) =>
                ApplyToEnemy(Effect(Balance.RageStrikeEffectId), target, 0, rage: true);

            /// <summary>按已学技能顺序判断能否激活，再按配表顺序执行其步骤；返回即时造成的总伤害。</summary>
            internal int Trigger(SkillTiming timing, int target)
            {
                int damage = 0;
                foreach (int buildId in Run.skills)
                {
                    int skillId = game.skills.GetById(buildId).skillId;
                    if (!game.data.battleSkillRules.TryGetValue(skillId, out var rule) || !CanActivate(rule, timing))
                        continue;

                    foreach (var step in rule.Steps)
                        damage += Execute(step, buildId, target);
                }
                return damage;
            }

            /// <summary>以首个生效回合为起点检查冷却；冷却为零仅在该回合有机会触发，满足时机后才消耗概率判定。</summary>
            private bool CanActivate(SkillRule rule, SkillTiming timing)
            {
                int elapsed = Run.round - rule.FirstRound;
                if (rule.Timing != timing || elapsed < 0) return false;
                bool due = rule.Cooldown == 0 ? elapsed == 0 : elapsed % rule.Cooldown == 0;
                return due && Roll(random, rule.Chance);
            }

            private Definition Effect(int id) => game.data.battleEffects.GetById(id);

            /// <summary>执行一个效果步骤。单体多段攻击在目标死亡后重新选敌，全体攻击每一段都遍历当时存活的敌人。</summary>
            private int Execute(CapybaraConfig.BattleSkillStep step, int buildId, int target)
            {
                var effect = Effect(step.EffectId);
                int count = step.Count;
                if (effect.Kind == CapybaraConfig.BattleEffect.Lightning) count += Math.Max(0, player.Stat("ThunderCount"));
                if (effect.Kind == CapybaraConfig.BattleEffect.Knife) count += Math.Max(0, player.Stat("RoundStartKnifeCount") - 1);
                int damage = 0;
                for (int shot = 0; shot < count; shot++)
                {
                    switch (step.Target)
                    {
                        case SkillTarget.Self:
                            ApplyToHero(effect, buildId);
                            break;
                        case SkillTarget.Enemy:
                            if (target < 0 || Run.enemies[target].hp <= 0)
                                target = Run.enemies.FindIndex(enemy => enemy.hp > 0);
                            if (target < 0) return damage;
                            damage += ApplyToEnemy(effect, target, buildId);
                            break;
                        case SkillTarget.AllEnemies:
                            for (int i = 0; i < Run.enemies.Count; i++)
                                if (Run.enemies[i].hp > 0) damage += ApplyToEnemy(effect, i, buildId);
                            break;
                        default:
                            throw new InvalidOperationException($"Unsupported target {step.Target} for skill {buildId}.");
                    }
                }
                return damage;
            }

            /// <summary>治疗和护盾的倍率以最大生命为基数，怒气使用点数；重复施盾取较高盾值。</summary>
            private void ApplyToHero(Definition effect, int buildId)
            {
                switch ((CombatEffect)effect.Kind)
                {
                    case CombatEffect.Heal:
                        int maxHp = player.Stat("HPMax");
                        game.Heal(report, maxHp, maxHp * effect.Magnitude / 100, buildId);
                        break;
                    case CombatEffect.Shield:
                        int shield = player.Stat("HPMax") * effect.Magnitude / 100;
                        Run.shield = Math.Max(Run.shield, shield);
                        if (shield > 0) Status(CombatAction.Hero, Run.hp, CombatEffect.Shield, buildId, shield);
                        break;
                    case CombatEffect.Rage:
                        game.IncreaseRecharge(effect.Magnitude);
                        Status(CombatAction.Hero, Run.hp, CombatEffect.Rage, buildId);
                        break;
                    default:
                        throw new InvalidOperationException($"Effect {effect.Id} cannot target the hero.");
                }
            }

            /// <summary>持续伤害先登记到敌人状态；即时攻击结算伤害后再判断燃烧、控制或飞刀附加效果。</summary>
            private int ApplyToEnemy(Definition definition, int target, int buildId, bool rage = false)
            {
                var enemy = Run.enemies[target];
                int attack = Math.Max(1, player.Stat("Attack") - enemy.defense);
                var kind = (CombatEffect)definition.Kind;
                if (kind == CombatEffect.Poison || kind == CombatEffect.Bleed)
                {
                    if (kind == CombatEffect.Poison)
                        ApplyEffect(attack, definition.Magnitude, definition.Duration, ref enemy.poison, ref enemy.poisonTurns);
                    else
                        ApplyEffect(attack, definition.Magnitude, definition.Duration, ref enemy.bleed, ref enemy.bleedTurns);
                    Status(target, enemy.hp, kind, buildId);
                    return 0;
                }

                float bonus = kind switch
                {
                    CombatEffect.Lightning => player.Get("ThunderAdd%") + player.Get("ThunderAttackAdd%"),
                    CombatEffect.Knife => player.Get("KnifeAdd%"),
                    CombatEffect.SwordWave => player.Get("SwordkeeAdd%"),
                    CombatEffect.Fire or CombatEffect.Explosion or CombatEffect.Ice or CombatEffect.Spear => 0,
                    _ => throw new InvalidOperationException($"Effect {definition.Id} cannot target an enemy.")
                };
                float power = definition.Magnitude * (1 + bonus / 100);
                float modifier = player.Get("DamageAdd%") + player.Get("SkillDamageAdd%") + (rage ? player.Get("BigSkillDamageAdd%") : 0);
                int damage = game.Strike(report, CombatActionKind.SkillStrike, CombatAction.Hero, target,
                    Math.Max(1, (int)Math.Round(attack * power * Math.Max(0, 1 + modifier / 100) / 100)), effect: kind, skillId: buildId);
                if (kind == CombatEffect.Fire && enemy.hp > 0 && Roll(random, Balance.BurnChance + player.Get("TriggerFireBuffAdd%")))
                {
                    ApplyEffect(attack, Balance.BurnPower, Balance.BurnTurns, ref enemy.burn, ref enemy.burnTurns);
                    Status(target, enemy.hp, CombatEffect.Fire, buildId);
                }
                if (enemy.hp > 0 && (kind == CombatEffect.Explosion || kind == CombatEffect.Ice && Roll(random, Balance.FreezeChance + player.Get("Frozen%"))))
                {
                    enemy.stunTurns = 1;
                    Status(target, enemy.hp, CombatEffect.Ice, buildId);
                }
                if (kind == CombatEffect.Knife) damage += ApplyKnifeProcs(target, buildId);
                return damage;
            }

            /// <summary>按中毒、回怒、治疗、落雷的固定顺序判定飞刀附加效果，以保持同一种子的战报可复现。</summary>
            private int ApplyKnifeProcs(int target, int buildId)
            {
                var enemy = Run.enemies[target];
                if (enemy.hp > 0 && Roll(random, player.Get("KnifePoison%")))
                    ApplyToEnemy(Effect(Balance.KnifePoisonEffectId), target, buildId);
                if (Roll(random, player.Get("KnifeRage%"))) game.IncreaseRecharge(Balance.SkillRecharge);
                if (Roll(random, player.Get("KnifeRevert%")))
                {
                    int maxHp = player.Stat("HPMax");
                    game.Heal(report, maxHp, maxHp * Balance.KnifeHealPercent / 100, buildId);
                }
                if (enemy.hp > 0 && Roll(random, player.Get("KnifeThunder%")))
                    return ApplyToEnemy(Effect(Balance.KnifeLightningEffectId), target, buildId);
                return 0;
            }

            private void Status(int target, int hp, CombatEffect kind, int skillId, int amount = 0) =>
                report.Add(CombatActionKind.SkillStatus, CombatAction.Hero, target, amount, hp, effect: kind, skillId: skillId);
        }
    }
}
