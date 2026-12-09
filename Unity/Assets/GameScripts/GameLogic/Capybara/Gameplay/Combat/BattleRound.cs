using System.Collections.Generic;
using System;

namespace CapybaraRebuild
{
    /// <summary>战报中用于区分普通攻击、状态伤害、治疗等动作的类别。</summary>
    public enum CombatActionKind
    {
        Attack, Combo, Counter, PetStrike, ArtifactStrike, EnemyAttack,
        Dodge, Poison, Burn, Bleed, Heal, Revive, SkillStrike, SkillStatus
    }

    /// <summary>战斗逻辑与视图之间传递的效果标识，数值对应配置定义。</summary>
    public enum CombatEffect
    {
        None = (int)CapybaraConfig.BattleEffect.None,
        Lightning = (int)CapybaraConfig.BattleEffect.Lightning,
        Fire = (int)CapybaraConfig.BattleEffect.Fire,
        Ice = (int)CapybaraConfig.BattleEffect.Ice,
        Knife = (int)CapybaraConfig.BattleEffect.Knife,
        SwordWave = (int)CapybaraConfig.BattleEffect.SwordWave,
        Spear = (int)CapybaraConfig.BattleEffect.Spear,
        Explosion = (int)CapybaraConfig.BattleEffect.Explosion,
        Poison = (int)CapybaraConfig.BattleEffect.Poison,
        Bleed = (int)CapybaraConfig.BattleEffect.Bleed,
        Heal = (int)CapybaraConfig.BattleEffect.Heal,
        Shield = (int)CapybaraConfig.BattleEffect.Shield,
        Rage = (int)CapybaraConfig.BattleEffect.Rage
    }

    /// <summary>决定当前回合结束后继续行动、切换波次或进入结算。</summary>
    public enum BattleRoundOutcome { Continue, NextWave, Victory, Defeat }

    /// <summary>以动作、技能和效果归类累计有效伤害或治疗。</summary>
    [Serializable]
    public sealed class BattleStatistic
    {
        /// <summary>用于归类统计的动作类型。</summary>
        public CombatActionKind kind;
        /// <summary>统计条目对应的战斗特效。</summary>
        public CombatEffect effect;
        /// <summary>关联的构筑技能标识。</summary>
        public int skillId;
        /// <summary>本条目累计的有效伤害或恢复量。</summary>
        public long value;

        /// <summary>该统计值是否计入恢复分类。</summary>
        internal bool IsRecovery => kind==CombatActionKind.Heal;

        /// <summary>统计我方有效伤害与治疗；连击合入普攻，技能按构筑条目汇总。</summary>
        /// <param name="rows">就地更新的角色累计伤害与恢复统计。</param>
        /// <param name="action">待计入累计统计的已结算动作。</param>
        internal static void Record(List<BattleStatistic> rows,CombatAction action)
        {
            // DamageStatisticsDataModule uses real HP and shield changes from the hurt report.
            bool recovery=action.Kind==CombatActionKind.Heal;
            if(action.Source>=0 || (recovery ? action.Amount<=1 : action.Target<0 ||
                action.Kind==CombatActionKind.SkillStatus)) return;
            long value=(long)action.Amount+(recovery?0:action.Absorbed);
            if(value<=0) return;
            var kind=action.Kind==CombatActionKind.Combo?CombatActionKind.Attack:action.Kind;
            var effect=action.SkillId==0?action.Effect:CombatEffect.None;
            int index=rows.FindIndex(r=>r.kind==kind && r.skillId==action.SkillId && r.effect==effect);
            var next=new BattleStatistic{kind=kind,effect=effect,skillId=action.SkillId,value=value};
            // Replace a row so the playback UI can keep a shallow snapshot of committed rounds.
            if(index<0) rows.Add(next);
            else
            {
                next.value+=rows[index].value;
                rows[index]=next;
            }
        }

        /// <summary>以最高统计值为基准换算显示百分比。</summary>
        /// <param name="maximum">参与比较的最大累计值，非正值时返回 0。</param>
        internal int RelativePercent(long maximum) => maximum<=0?0:Math.Max(1,(int)(value*100m/maximum));
    }

    /// <summary>计算角色移动终点，保留近战所需的模型间距。</summary>
    internal static class BattleSpacing
    {
        /// <summary>角色相向移动时保留的最小身位间隔。</summary>
        internal const float BodyGap=.016f;

        /// <summary>沿移动方向限制终点，为前方角色留出间距。</summary>
        /// <param name="start">本次操作的起点。</param>
        /// <param name="destination">期望到达的终点。</param>
        /// <param name="obstacle">移动方向上的障碍位置。</param>
        /// <param name="clearance">与障碍或对方模型之间保留的间距。</param>
        internal static float StopBefore(float start,float destination,float obstacle,float clearance)
        {
            if(destination>start && obstacle>start)
                return Math.Min(destination,Math.Max(start,obstacle-clearance));
            if(destination<start && obstacle<start)
                return Math.Max(destination,Math.Min(start,obstacle+clearance));
            return destination;
        }
    }

    /// <summary>战斗演出使用的接敌、近战位移和命中时间计算。</summary>
    internal static class BattleMotion
    {
        // The sword's action nodes fire on frame 6 and end on frame 21 at 30 Hz.
        /// <summary>剑击动作开始到命中帧的时间，单位为秒。</summary>
        internal const float SwordImpact=6f/30f;
        /// <summary>冰锥表现开始到命中时机的时间，单位为秒。</summary>
        internal const float IcicleImpact=2f/30f;
        /// <summary>飞刀投射物的飞行时间，单位为秒。</summary>
        internal const float KnifeFlight=8f/30f;
        /// <summary>近战前冲用时，单位为秒。</summary>
        internal const float MeleeAdvance=3f/30f;
        /// <summary>攻击后归位用时，单位为秒。</summary>
        internal const float MeleeReturn=6f/30f;
        /// <summary>接敌演出的总时长，单位为秒。</summary>
        internal const float EncounterDuration=.60f;
        /// <summary>镜头在接敌期间的水平推进量，以视口宽度为单位；从世界横坐标扣除镜头偏移可得到屏幕横坐标。</summary>
        internal const float EncounterTravel=.48f;
        /// <summary>主角正常行进时的水平位置。</summary>
        internal const float HeroTrail=.34f;
        /// <summary>主角在战斗中的基准位置。</summary>
        internal const float HeroHome=.245f;
        /// <summary>敌方在战斗中的基准位置。</summary>
        internal const float EnemyHome=.772f;

        /// <summary>根据暂停、遭遇和旅程阶段判断场景是否继续前进。</summary>
        /// <param name="phase">当前所处的玩法或动作阶段。</param>
        /// <param name="paused">战斗演出是否暂停。</param>
        /// <param name="battlePending">是否已有待开始的战斗。</param>
        internal static bool CanTravel(Phase phase,bool paused,bool battlePending) =>
            !paused && (phase==Phase.Trail || battlePending);

        // EventMemberController.PlayerNormalSpeed, in world units per second.
        /// <summary>获取步行或乘筏时每秒移动的世界距离。</summary>
        /// <param name="onRaft">角色是否乘坐木筏。</param>
        internal static float JourneySpeed(bool onRaft) => onRaft?2f:4f;

        /// <summary>计算近战角色在前冲、命中和归位期间的位移比例。</summary>
        /// <param name="time">当前动作的采样时间。</param>
        /// <param name="advance">前冲的时长，单位为秒。</param>
        /// <param name="returnAt">前冲后开始归位的时间，单位为秒。</param>
        /// <param name="duration">本次演出的总时长，单位为秒。</param>
        internal static float MeleeFraction(float time,float advance,float returnAt,float duration)
        {
            if(time<=0 || time>=duration) return 0;
            if(time<advance) return EaseOut(time/advance);
            if(time<=returnAt) return 1;
            return 1-EaseOut((time-returnAt)/(duration-returnAt));
        }

        /// <summary>计算接敌阶段的进度。</summary>
        /// <param name="time">从接敌演出开始计的秒数。</param>
        internal static float EncounterProgress(float time) =>
            EaseOut(Math.Max(0,Math.Min(1,time/EncounterDuration)));

        /// <summary>将接敌进度映射为镜头推进量。</summary>
        /// <param name="time">当前动作的采样时间。</param>
        internal static float EncounterCameraProgress(float time)
        {
            const float headStart=.022f;
            float progress=Math.Max(0,Math.Min(1,(time-headStart)/(EncounterDuration-headStart)));
            return progress*progress*(3-2*progress);
        }

        /// <summary>计算接敌期间主角的世界横坐标。</summary>
        /// <param name="time">接敌开始后经过的秒数。</param>
        internal static float EncounterHeroWorldX(float time) =>
            HeroTrail+(EncounterTravel+HeroHome-HeroTrail)*EncounterProgress(time);

        /// <summary>计算接敌期间主角在画面中的横向位置。</summary>
        /// <param name="time">当前动作的采样时间。</param>
        internal static float EncounterHeroScreenX(float time) =>
            EncounterHeroWorldX(time)-EncounterTravel*EncounterCameraProgress(time);

        /// <summary>用缓出曲线平滑动作结束前的位移。</summary>
        /// <param name="progress">当前进度或对应的进度记录。</param>
        private static float EaseOut(float progress) => progress*(2-progress);
    }

    /// <summary>回合内已经结算的一次动作。携带实际伤害、吸收量和目标剩余生命，供界面播放和统计共用。</summary>
    public readonly struct CombatAction
    {
        /// <summary>主角、宠物和神器的动作来源编号，与非负敌方编号区分。</summary>
        public const int Hero = -1, Pet = -2, Artifact = -3;

        /// <summary>动作类型，决定结算记录的解释与播放方式。</summary>
        public readonly CombatActionKind Kind;
        /// <summary>来源和目标编号、动作数值、结算后目标生命及护盾吸收量。</summary>
        public readonly int Source, Target, Amount, TargetHp, Absorbed;
        /// <summary>是否为暴击。</summary>
        public readonly bool Critical;
        /// <summary>本动作使用的特效类别。</summary>
        public readonly CombatEffect Effect;
        /// <summary>触发本动作的技能标识。</summary>
        public readonly int SkillId;

        /// <summary>构造一条已结算的战斗动作。</summary>
        /// <param name="kind">战报回放使用的动作类别。</param>
        /// <param name="source">动作来源编号，我方主角与伙伴使用专属编号。</param>
        /// <param name="target">动作目标编号；敌方使用本波次中的位置。</param>
        /// <param name="amount">动作实际作用的数值。</param>
        /// <param name="targetHp">本次动作结算后的目标生命。</param>
        /// <param name="absorbed">本次被护盾抵消的伤害量。</param>
        /// <param name="critical">此次动作是否暴击。</param>
        /// <param name="effect">供回放选择技能表现的效果标识。</param>
        /// <param name="skillId">触发该动作的构筑条目标识。</param>
        internal CombatAction(CombatActionKind kind, int source, int target, int amount,
            int targetHp, int absorbed = 0, bool critical = false, CombatEffect effect = CombatEffect.None, int skillId = 0)
        {
            Kind = kind;
            Source = source;
            Target = target;
            Amount = amount;
            TargetHp = targetHp;
            Absorbed = absorbed;
            Critical = critical;
            Effect = effect;
            SkillId = skillId;
        }
    }

    /// <summary>单回合的有序战报，由玩法层追加动作，回合结束后与胜负或换波结果一起交给调用方。</summary>
    public sealed class BattleRound
    {
        /// <summary>按结算顺序追加的动作列表。</summary>
        private readonly List<CombatAction> actions = new List<CombatAction>();

        /// <summary>战报所属的回合编号。</summary>
        public int Number { get; }
        /// <summary>供回放层顺序读取的动作集合。</summary>
        public IReadOnlyList<CombatAction> Actions => actions;
        /// <summary>本回合结束后应继续、切波、胜利或失败。</summary>
        public BattleRoundOutcome Outcome { get; internal set; }

        /// <summary>初始化回合编号与动作记录。</summary>
        /// <param name="number">回合或条目的编号。</param>
        internal BattleRound(int number) => Number = number;

        /// <summary>把本次结算的动作追加到回合报告。</summary>
        /// <param name="kind">动作分类。</param>
        /// <param name="source">动作来源编号，我方主角与伙伴使用专属编号。</param>
        /// <param name="target">动作目标编号；敌方使用本波次中的位置。</param>
        /// <param name="amount">动作实际作用的数值。</param>
        /// <param name="targetHp">动作结算后目标剩余的生命值。</param>
        /// <param name="absorbed">本次由护盾吸收的数值。</param>
        /// <param name="critical">此次动作是否暴击。</param>
        /// <param name="effect">本次动作关联的效果。</param>
        /// <param name="skillId">玩法配置中的技能标识。</param>
        internal void Add(CombatActionKind kind, int source, int target, int amount, int targetHp,
            int absorbed = 0, bool critical = false, CombatEffect effect = CombatEffect.None, int skillId = 0) =>
            actions.Add(new CombatAction(kind, source, target, amount, targetHp, absorbed, critical, effect, skillId));
    }
}
