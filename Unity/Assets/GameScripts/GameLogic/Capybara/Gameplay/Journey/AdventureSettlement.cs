using System;
using System.Collections.Generic;
using System.Linq;

namespace CapybaraRebuild
{
    public sealed partial class Adventure
    {
        /// <summary>放弃本次冒险并进入结算。</summary>
        public void Abandon()
        {
            if (Run == null || Phase == Phase.Result) return;
            End(false);
            Commit();
        }

        /// <summary>按每日远征、挑战波次或普通章节结算当天奖励，并选择继续行进或结束旅程。</summary>
        private void FinishStage()
        {
            if (Run.dailyLoop)
            {
                int dailyIndex = Array.IndexOf(ActiveChallenge.rewardStage, Run.stage);
                if (dailyIndex >= 0 && (Profile.dailyRewardDate != Run.dailyDate || Run.stage > Profile.dailyRewardStage) &&
                    !Run.claimed.Contains(Run.stage))
                {
                    Run.claimed.Add(Run.stage);
                    var drop = data.drops.GetById(ActiveChallenge.dropID[dailyIndex]);
                    var random = new SeededRandom(Run.seed, Run.stage, 35);
                    foreach (var reward in drop.rewards)
                        if (random.Next(100) < reward.rate) AddRunReward(reward);
                    Record($"达到每日远征第 {Run.stage} 步奖励。");
                }
                Run.phase = Phase.Trail;
                return;
            }
            if (ActiveChallenge is Challenge challenge)
            {
                foreach (var reward in challenge.waves[Run.stage - 1].prizes ?? Array.Empty<Reward>())
                    AddRunReward(reward);
                if (Run.stage < challenge.waves.Length) Run.phase = Phase.Trail;
                else End(true);
                return;
            }
            int index = Array.IndexOf(Chapter.rewardStage, Run.stage);
            if (index >= 0 && !Run.claimed.Contains(Run.stage))
            {
                Run.claimed.Add(Run.stage);
                int dropId = index < Chapter.dropID.Length ? Chapter.dropID[index] : 0;
                var rng = new SeededRandom(Run.seed, Run.stage, 35);
                foreach (var reward in ChapterRewards(Chapter, Run.stage))
                {
                    if (rng.Next(100) >= reward.rate) continue;
                    AddRunReward(reward);
                }
                if (index < Chapter.staminaReturn.Length) Run.refundedStamina += Chapter.staminaReturn[index];
                Record($"到达章节奖励节点 · 掉落组 {dropId}");
            }
            if (Run.stage >= Chapter.totalStage) End(true);
            else Run.phase = Phase.Trail;
        }

        /// <summary>把金币、返还体力和其他掉落分别计入本局，供旅程结算使用。</summary>
        /// <param name="reward">当前处理的奖励。</param>
        private void AddRunReward(Reward reward)
        {
            if (reward.id == 1) Run.milestoneGold += reward.count;
            else if (reward.id == 9) Run.refundedStamina += reward.count;
            else AddReward(Run.loot, reward);
        }

        /// <summary>将旅程转入结果阶段并登记结算。已进入结果阶段的旅程直接返回，防止重复结算。</summary>
        /// <param name="won">本场或本局是否胜利。</param>
        private void End(bool won)
        {
            if (Phase == Phase.Result) return;
            if (!won) Run.pendingBattleReward = null;
            Run.won = won;
            Run.phase = Phase.Result;
            if (Run.dailyLoop && Run.claimed.Count > 0)
            {
                int previous = Profile.dailyRewardDate == Run.dailyDate ? Profile.dailyRewardStage : 0;
                Profile.dailyRewardDate = Run.dailyDate;
                Profile.dailyRewardStage = Math.Max(previous, Run.claimed.Max());
            }
            if (won) AddActivity(ActiveChallenge?.mode == 6 ? CampBalance.DailyWinActivity : CampBalance.WinActivity);
            if (won && ActiveChallenge is Challenge challenge)
            {
                if (challenge.mode == 6)
                    Profile.lastDailyClaim = Run.dailyDate;
                else
                {
                    var progress = Progress(challenge.mode, challenge.track);
                    if (progress == null)
                    {
                        progress = new ChallengeProgress { mode = challenge.mode, track = challenge.track };
                        Profile.challenges.Add(progress);
                    }
                    progress.wins++;
                    if (challenge.mode == 3)
                    {
                        progress.hasClearIds = true;
                        (progress.clearedLevels ??= new List<int>()).Add(challenge.id);
                    }
                }
                if (!Run.dailyLoop) foreach (var reward in challenge.prizes) AddRunReward(reward);
            }
            Profile.gold += Run.gold + Run.milestoneGold;
            foreach (var reward in Run.loot) AddReward(Profile.inventory, reward);
            Profile.stamina = Math.Min(StaminaLimit, Profile.stamina + Run.refundedStamina);
            if (!won || ActiveChallenge != null) return;
            if (!Profile.cleared.Contains(Run.chapter)) Profile.cleared.Add(Run.chapter);
            var next = data.chapters.WhereKey(id => id > Run.chapter).FirstOrDefault();
            if (next != null && next.id > Profile.highest)
            {
                if (Profile.campChapter == Run.chapter) Profile.campChapter = next.id;
                Profile.highest = next.id;
            }
        }

        /// <summary>结束本局并恢复营地状态。</summary>
        public void ReturnToCamp()
        {
            if (Phase != Phase.Result) return;
            Save.run = null;
            Commit();
        }

        /// <summary>追加本次事件的文字、天数和运势；超出保留上限时同步裁剪关联记录。</summary>
        /// <param name="entry">当前处理的条目。</param>
        /// <param name="fortune">本事件记录的运势。</param>
        /// <param name="attributes">本次参与计算的属性集合。</param>
        /// <param name="skillName">用于展示的技能名称。</param>
        private void Record(string entry, JournalFortune fortune = JournalFortune.None, string attributes = null, string skillName = null)
        {
            Run.journal.Add(entry);
            Run.journalDays.Add(Run.stage);
            Run.journalFortunes.Add(fortune);
            Run.journalSerial++;
            if (!string.IsNullOrEmpty(attributes) || !string.IsNullOrEmpty(skillName))
                Run.journalModifiers.Add(new JournalModifier { serial = Run.journalSerial, attributes = attributes, skillName = skillName });
            if (Run.journal.Count > 96)
            {
                Run.journal.RemoveAt(0);
                Run.journalDays.RemoveAt(0);
                Run.journalFortunes.RemoveAt(0);
                Run.journalModifiers.RemoveAll(modifier => modifier.serial <= Run.journalSerial - Run.journal.Count);
            }
        }
    }
}
