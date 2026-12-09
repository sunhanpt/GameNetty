using System;
using System.Collections.Generic;
using System.Linq;

namespace CapybaraRebuild
{
    public sealed partial class Adventure
    {
        /// <summary>参与天赋培养的属性条目。</summary>
        internal static readonly string[] TalentAttributes = { "HPMax", "Attack", "Defence" };
        /// <summary>培养阶段的配置。</summary>
        internal IReadOnlyList<Talent> TalentStages => data.talents;
        /// <summary>天赋阶位配置。</summary>
        internal IReadOnlyList<TalentRank> TalentRanks => data.talentRanks;
        /// <summary>各阶段的奖励节点。</summary>
        internal IReadOnlyList<TalentMilestone> TalentMilestones => data.talentMilestones;
        /// <summary>当前培养进度所对应的配置。</summary>
        internal Talent CurrentTalent => FindTalent(out _);

        /// <summary>是否已记录各天赋的单独等级。</summary>
        private bool HasIndividualTalentLevels => Profile.talentAttributeLevels?.Length == TalentAttributes.Length;

        /// <summary>将累计天赋等级映射到配置阶段，并返回阶段内等级；所有阶段完成时返回 null。</summary>
        /// <param name="levelInStage">阶段内部的级别。</param>
        private Talent FindTalent(out int levelInStage)
        {
            levelInStage = Math.Max(0, Profile.talentLevel);
            foreach (var stage in TalentStages)
            {
                if (levelInStage < stage.levels) return stage;
                levelInStage -= stage.levels;
            }
            return null;
        }

        /// <summary>读取当前阶段某项属性的等级。旧档只记录了共享等级，按当时的共同进度恢复。</summary>
        /// <param name="attribute">需要查询或修改的属性。</param>
        internal int TalentAttributeLevel(int attribute)
        {
            var stage = FindTalent(out int shared);
            if (stage == null) return TalentStages.LastOrDefault()?.levels ?? 0;
            return HasIndividualTalentLevels
                ? Math.Clamp(Profile.talentAttributeLevels[attribute], 0, stage.levels)
                : shared;
        }

        /// <summary>当前培养进度折算的经验。</summary>
        internal int TalentExperience
        {
            get
            {
                var stage = FindTalent(out int shared);
                if (stage == null) return TalentStages.Sum(talent => talent.levels) * TalentAttributes.Length;
                if (!HasIndividualTalentLevels) return Math.Max(0, Profile.talentLevel) * TalentAttributes.Length;
                return stage.experience + Profile.talentAttributeLevels.Sum(level => Math.Clamp(level, 0, stage.levels));
            }
        }

        /// <summary>当前等级培养一次的消耗。</summary>
        public int TalentCost => CurrentTalent?.cost ?? 0;
        /// <summary>是否具备当前培养所需的资源与进度。</summary>
        public bool CanTrainTalent => Run == null && TalentCost > 0 && Profile.gold >= TalentCost;

        // Existing callers can keep training all attributes together while using a legacy save.
        /// <summary>执行营地天赋培养并结算消耗。</summary>
        public bool TrainTalent()
        {
            if (!CanTrainTalent) return false;
            if (HasIndividualTalentLevels)
            {
                var stage = CurrentTalent;
                for (int i = 0; i < TalentAttributes.Length; i++)
                    if (TalentAttributeLevel(i) < stage.levels) return TrainTalentAttribute(i);
                return false;
            }

            Profile.gold -= TalentCost;
            Profile.talentLevel++;
            GrantTalentRewards(Profile.talentLevel - 1, Profile.talentLevel);
            Commit();
            return true;
        }

        /// <summary>提升指定天赋属性的培养进度。</summary>
        /// <param name="attribute">需要查询或修改的属性。</param>
        internal bool TrainTalentAttribute(int attribute)
        {
            if ((uint)attribute >= (uint)TalentAttributes.Length || !CanTrainTalent || !CampTalentUnlocked) return false;
            var stage = FindTalent(out int shared);
            if (TalentAttributeLevel(attribute) >= stage.levels) return false;

            int previousExperience = TalentExperience;
            if (!HasIndividualTalentLevels)
            {
                Profile.talentAttributeLevels = Enumerable.Repeat(shared, TalentAttributes.Length).ToArray();
                Profile.talentLevel -= shared;
            }
            Profile.gold -= stage.cost;
            Profile.talentAttributeLevels[attribute]++;
            if (Profile.talentAttributeLevels.All(level => level >= stage.levels))
            {
                Profile.talentLevel += stage.levels;
                Array.Clear(Profile.talentAttributeLevels, 0, TalentAttributes.Length);
            }
            GrantTalentRewards(previousExperience, TalentExperience);
            Commit();
            return true;
        }

        /// <summary>枚举天赋培养使用的配置条目。</summary>
        /// <param name="milestone">当前要处理的进度节点。</param>
        internal static IEnumerable<Reward> TalentItems(TalentMilestone milestone)
        {
            if (milestone.kind != 1) yield break;
            foreach (string term in (milestone.reward ?? "").Split('|'))
            {
                var parts = term.Split(',');
                if (parts.Length == 2 && int.TryParse(parts[0], out int item) && item > 0 &&
                    int.TryParse(parts[1], out int count) && count > 0)
                    yield return new Reward { id = item, count = count };
            }
        }

        /// <summary>发放天赋阶段奖励。</summary>
        /// <param name="previousExperience">变化前的经验值。</param>
        /// <param name="experience">当前处理的经验数值。</param>
        private void GrantTalentRewards(int previousExperience, int experience)
        {
            foreach (var milestone in TalentMilestones)
            {
                if (milestone.level <= previousExperience || milestone.level > experience) continue;
                foreach (var reward in TalentItems(milestone))
                    ApplyProfileReward(reward);
            }
        }

        /// <summary>将已培养天赋的加成计入角色属性。</summary>
        /// <param name="result">已结算的操作结果。</param>
        private void AddTalentBonuses(Attributes result)
        {
            var current = FindTalent(out int shared);
            foreach (var stage in TalentStages)
            {
                if (stage == current)
                {
                    if (!HasIndividualTalentLevels) result.AddScaled(stage.attributes, shared);
                    else
                    {
                        var increments = new Attributes();
                        increments.Add(stage.attributes);
                        for (int i = 0; i < TalentAttributes.Length; i++)
                        {
                            string key = TalentAttributes[i];
                            result.Add(key, increments.Get(key) * TalentAttributeLevel(i));
                        }
                    }
                    break;
                }
                result.AddScaled(stage.attributes, stage.levels);
                result.Add(stage.completion);
            }

            int experience = HasIndividualTalentLevels ? TalentExperience : Profile.talentLevel;
            foreach (var milestone in TalentMilestones)
                if ((milestone.kind == 2 || milestone.kind == 3) && milestone.level <= experience)
                    result.Add(milestone.reward);
        }
    }
}
