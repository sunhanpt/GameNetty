using System;
using System.Collections.Generic;
using System.Linq;

namespace CapybaraRebuild
{
    public sealed partial class Adventure
    {
        /// <summary>当前可供选择的技能条目。</summary>
        public SkillOfferOrigin CurrentSkillOffer => Phase != Phase.Skill ? SkillOfferOrigin.Unspecified :
            Run.skillOfferOrigin != SkillOfferOrigin.Unspecified ? Run.skillOfferOrigin :
            Run.skillAtStart ? SkillOfferOrigin.Begin : Run.eventKind == 6 ? SkillOfferOrigin.Event : SkillOfferOrigin.LevelUp;

        /// <summary>本轮还可刷新的次数。</summary>
        public int SkillRefreshesRemaining => CurrentSkillOffer == SkillOfferOrigin.LevelUp && ActiveChallenge == null
            ? Math.Max(0, (int)Math.Floor(Player().Get("GetSelectSkillCountByUpgrade")) - Run.skillRefreshCount) : 0;

        /// <summary>按标识查找技能定义。</summary>
        /// <param name="id">目标条目的标识。</param>
        public Skill FindSkill(int id) => skills.GetById(id);
        /// <summary>将战斗技能标识转换为显示名称。</summary>
        /// <param name="id">目标条目的标识。</param>
        internal string BattleSkillName(int id) => skills.TryGetValue(id, out var skill) ? skill.name : null;

        /// <summary>查询技能组可达到的最高等级。</summary>
        /// <param name="groupId">配置分组标识。</param>
        internal int SkillGroupMaxLevel(int groupId) => data.builds.InGroup(groupId).Max(s => s.level);
        /// <summary>下一次升级需要的经验。</summary>
        public int NextExperience => data.experience.FirstOrDefault(r => r.groupId == JourneyBalance.ExperienceGroup && r.lv == Run.level)?.expToNext ?? JourneyBalance.FallbackExperience;

        /// <summary>根据本局已有技能筛选候选项。</summary>
        /// <param name="source">本次变换或动作的来源。</param>
        private IEnumerable<Skill> SkillCandidates(int source) => data.builds.Where(s => s.unlockChapter <= (ActiveChallenge == null ? Run.chapter : Profile.highest) && s.source.Contains(source) && s.weight > 0
                && s.kind == 0 && s.heroSource == 0 && (s.outsideSource?.Length ?? 0) < 2 && (s.level > 1 || s.initShield <= 0)
                && (source == 108 || data.battleSkillRules.ContainsKey(s.skillId) || Useful(s.attributes) || Useful(s.skillAttributes))
                && !Run.skills.Contains(s.id)
                && MeetsRequirements(s)
                && (s.level <= 1 ? !Run.skills.Any(id => skills.GetById(id).groupId == s.groupId) : Run.skills.Any(id => skills.GetById(id).groupId == s.groupId && skills.GetById(id).level == s.level - 1)))
                .OrderBy(s => s.id);

        /// <summary>初始化挑战模式的技能选取。</summary>
        /// <param name="id">目标条目的标识。</param>
        /// <param name="origin">本次操作或移动的来源。</param>
        private bool StartChallengeOffer(int id, SkillOfferOrigin origin)
        {
            var rule = ChallengeSkillRule(id);
            Run.challengeOfferId = id;
            Run.offerRoundsLeft = rule.rounds;
            return DealChallengeRound(rule, origin);
        }

        /// <summary>生成本轮挑战可选择的选项。</summary>
        /// <param name="rule">当前步骤遵循的配置规则。</param>
        /// <param name="origin">本次操作或移动的来源。</param>
        private bool DealChallengeRound(ChallengeOffer rule, SkillOfferOrigin origin)
        {
            if (PrepareSkill(origin, rule.source, rule.count))
            {
                Run.offerPicksLeft = Math.Min(rule.picks, Run.choices.Count);
                return true;
            }
            Run.challengeOfferId = Run.offerRoundsLeft = Run.offerPicksLeft = 0;
            return false;
        }

        /// <summary>查询当前挑战的技能发放规则。</summary>
        /// <param name="id">目标条目的标识。</param>
        private ChallengeOffer ChallengeSkillRule(int id) =>
            data.challengeOffers.First(r => r.id == id && r.season == (Run.challengeMode == 8));

        /// <summary>根据获得来源准备一轮选技。</summary>
        /// <param name="origin">本次操作或移动的来源。</param>
        /// <param name="source">本次变换或动作的来源。</param>
        /// <param name="offerSize">本轮需要生成的候选数量。</param>
        private bool PrepareSkill(SkillOfferOrigin origin, int source = 1, int offerSize = 0)
        {
            var candidates = SkillCandidates(source).ToList();
            if (candidates.Count == 0) return false;
            var random = new SeededRandom(Run.seed, Run.stage, Run.level + 100 + Run.offerRoundsLeft);
            int count = offerSize > 0 ? offerSize : SkillOfferSize;
            Run.choices.Clear();
            while (Run.choices.Count < count && candidates.Count > 0)
            {
                var picked = random.Weighted(candidates, s => s.weight);
                Run.choices.Add(picked.id);
                candidates.RemoveAll(s => s.groupId == picked.groupId);
            }
            Run.skillAtStart = origin == SkillOfferOrigin.Begin;
            Run.skillOfferOrigin = origin;
            Run.phase = Phase.Skill;
            return true;
        }

        /// <summary>一次选技展示的候选数。</summary>
        private int SkillOfferSize => Math.Max(JourneyBalance.MinimumSkillChoices, JourneyBalance.BaseSkillChoices - (int)Player().Get("SelectSkillCountCap"));

        /// <summary>刷新升级时的技能候选。根据本局种子和刷新次数还原抽选，并在成功后保存新候选。</summary>
        public bool RefreshSkillChoices()
        {
            if (SkillRefreshesRemaining <= 0) return false;

            var seed = SkillRefreshSeed(Run.skillRefreshCount + 1);
            ulong state = unchecked((ulong)(long)seed);
            uint roll = OriginalRandom.Step(ref state);
            int quality = RefreshQuality(roll);
            var candidates = SkillCandidates(1).ToList();
            var matching = candidates.Where(s => s.quality == quality).ToList();
            if (matching.Count > 0) candidates = matching;

            int count = SkillOfferSize;
            var choices = new List<int>(count);
            while (choices.Count < count && candidates.Count > 0)
            {
                // 同一次刷新沿用同一个随机值；每抽走一个候选，剩余总权重改变，下一次的落点随之变化。
                int index = (int)(roll % (uint)candidates.Sum(skill => skill.weight));
                int picked = 0;
                while (index >= candidates[picked].weight)
                    index -= candidates[picked++].weight;
                choices.Add(candidates[picked].id);
                candidates.RemoveAt(picked);
            }

            if (choices.Count < count)
            {
                while (choices.Count < count) choices.Add(100000);
                state = unchecked((ulong)(long)seed);
                var shuffled = new List<int>(count);
                while (choices.Count > 0)
                {
                    int pick = choices.Count == 1 ? 0 : (int)(OriginalRandom.Step(ref state) % (uint)choices.Count);
                    shuffled.Add(choices[pick]);
                    choices.RemoveAt(pick);
                }
                choices = shuffled;
            }

            Run.choices.Clear();
            Run.choices.AddRange(choices);
            Run.skillOfferOrigin = SkillOfferOrigin.LevelUp;
            Run.skillRefreshCount++;
            Commit();
            return true;
        }

        /// <summary>按配置确定刷新技能时使用的品质。</summary>
        /// <param name="roll">本次随机抽取的结果。</param>
        private int RefreshQuality(uint roll)
        {
            var weights = data.skillRefreshWeights;
            if (weights == null || weights.Length != 3) return -1;
            var attributes = Player();
            int common = weights[0];
            int gold = (int)(weights[1] * (1 + attributes.Get("OrangeSkillRate%") / 100));
            int red = (int)(weights[2] * (1 + attributes.Get("RedSkillRate%") / 100));
            int total = common + gold + red;
            if (total <= 0) return -1;
            int ticket = (int)(roll % (uint)total);
            return ticket < common ? 0 : ticket < common + gold ? 1 : 2;
        }

        /// <summary>根据本局状态计算可复现的刷新种子。</summary>
        /// <param name="consumed">本次已经消耗的份额。</param>
        internal int SkillRefreshSeed(int consumed)
        {
            // The shipped factory generates level seeds first, then alternating normal and ad seeds.
            int chapterExperienceGroup = JourneyBalance.ExperienceGroup;
            int levels = data.experience.Where(exp => exp.groupId == chapterExperienceGroup).Max(exp => exp.lv);
            int skip = levels + 2 * Math.Min(consumed, 99);
            ulong state = unchecked((ulong)(long)Run.seed);
            for (int i = 0; i < skip; i++) OriginalRandom.Step(ref state);
            return unchecked((int)OriginalRandom.Step(ref state));
        }

        /// <summary>检查角色是否满足技能前置条件。</summary>
        /// <param name="skill">本次结算或显示的技能。</param>
        private bool MeetsRequirements(Skill skill)
        {
            if (skill.compose != null && skill.compose.Length > 0) return false;
            var owned = new HashSet<int>(Run.skills.Select(id => skills.GetById(id).groupId));
            if (string.IsNullOrWhiteSpace(skill.needGroup)) return true;
            return skill.needGroup.Split('|').Any(option => option.Split('&').All(id => int.TryParse(id, out int group) && owned.Contains(group)));
        }

        /// <summary>判断候选技能是否仍能改善当前构筑。</summary>
        /// <param name="value">当前操作需要读取或应用的值。</param>
        private static bool Useful(string value)
        {
            var a = new Attributes();
            a.Add(value);
            return new[]{"Attack%","HPMax%","Defence%","CritRate%","NormalCritRate%","ComboRate%","NormalCombo%",
                "PoisonBaseAttack%","ThunderBaseAttack%","FireBaseAttack%","BleedBaseAttack%","VampireRate%",
                "Miss%","Revenge%","DamageReduction%","GlobalDamageReduction%","ComboDamageAdd%","RevengeDamageAdd%",
                "NormalDamageAdd%","BigSkillDamageAdd%","SkillDamageAdd%","RecoverAdd%"}.Any(k => a.Get(k) > 0);
        }

        /// <summary>应用选择并推进选技后的状态。</summary>
        /// <param name="id">目标条目的标识。</param>
        public void SelectSkill(int id)
        {
            if (Phase != Phase.Skill || !Run.choices.Contains(id)) return;
            if (Run.challengeOptionType == 3 && !Run.challengeBoxOpened) return;
            bool atStart = CurrentSkillOffer == SkillOfferOrigin.Begin;
            LearnSkill(skills.GetById(id));
            if (Run.challengeOptionType == 2)
            {
                int cost = skills.GetById(id).demonCost;
                Run.eventAttributes.Add("HPMax%=-" + cost);
                Run.hp = Math.Max(1, Math.Min(Run.hp, Player().Stat("HPMax")));
                Record($"与恶魔交易，生命上限减少 {cost}%。");
            }
            Run.challengeOptionType = 0;
            if (Run.challengeOfferId != 0)
            {
                Run.choices.Remove(id);
                if (--Run.offerPicksLeft > 0 && Run.choices.Count > 0) { Commit(); return; }
                var rule = ChallengeSkillRule(Run.challengeOfferId);
                if (--Run.offerRoundsLeft > 0 && DealChallengeRound(rule, CurrentSkillOffer)) { Commit(); return; }
                Run.challengeOfferId = Run.offerRoundsLeft = Run.offerPicksLeft = 0;
            }
            Run.choices.Clear();
            Run.skillOfferOrigin = SkillOfferOrigin.Unspecified;
            if (atStart)
            {
                if (Run.extraStartChoices > 0)
                {
                    Run.extraStartChoices--;
                    if (PrepareSkill(SkillOfferOrigin.Begin)) { Commit(); return; }
                }
                Run.phase = Phase.Trail;
            }
            else if (!QueueExperienceSkill()) FinishStage();
            Commit();
        }

        /// <summary>天使事件按生命上限恢复的百分比。</summary>
        internal int AngelRecoveryPercent => data.angelRecoveryPercent;

        /// <summary>结算天使事件给予的生命恢复。</summary>
        private void HealAtAngel()
        {
            int max = Player().Stat("HPMax");
            int before = Run.hp;
            Run.hp = (int)Math.Min(max, Run.hp + (long)max * AngelRecoveryPercent / 100);
            Record($"接受天使治疗，恢复 {Run.hp - before} 生命。");
        }

        /// <summary>应用挑战中的替代选项。</summary>
        public void ChooseChallengeAlternative()
        {
            if (Phase != Phase.Skill || Run.challengeOptionType is not (1 or 2)) return;
            if (Run.challengeOptionType == 1) HealAtAngel();
            else Record("拒绝了恶魔的交易。");
            Run.challengeOptionType = 0;
            Run.choices.Clear();
            Run.skillOfferOrigin = SkillOfferOrigin.Unspecified;
            FinishStage();
            Commit();
        }

        /// <summary>处理本轮挑战的开箱选择。</summary>
        public void OpenChallengeBox()
        {
            if (Phase != Phase.Skill || Run.challengeOptionType != 3 || Run.challengeBoxOpened) return;
            Run.challengeBoxOpened = true;
            Commit();
        }

        /// <summary>将技能加入本局构筑并应用学习效果。</summary>
        /// <param name="skill">本次结算或显示的技能。</param>
        private void LearnSkill(Skill skill)
        {
            int previous = Player().Stat("HPMax");
            Run.skills.RemoveAll(current => skills.GetById(current).groupId == skill.groupId || (skill.deleteGroup?.Contains(skills.GetById(current).groupId) ?? false));
            Run.skills.Add(skill.id);
            int next = Player().Stat("HPMax");
            Run.hp = Math.Clamp(Run.hp + Math.Max(0, next - previous) + next * Math.Max(0, skill.recoverHp) / 100, 1, next);
            Record("习得「" + skill.name + "」。", skillName: skill.name);
        }

        /// <summary>增加本局经验并处理达到的升级条件。</summary>
        /// <param name="amount">本次增加、扣除或显示的数值。</param>
        private void GrantExperience(int amount)
        {
            Run.experience += amount;
            QueueExperienceSkill();
        }

        /// <summary>记录因升级产生的待选技能。</summary>
        private bool QueueExperienceSkill()
        {
            var level = data.experience.FirstOrDefault(row => row.groupId == JourneyBalance.ExperienceGroup && row.lv == Run.level);
            if (level == null || level.expToNext <= 0 || Run.experience < level.expToNext) return false;
            int threshold = level.expToNext;
            Run.experience -= threshold;
            Run.level++;
            return PrepareSkill(SkillOfferOrigin.LevelUp);
        }
    }
}
