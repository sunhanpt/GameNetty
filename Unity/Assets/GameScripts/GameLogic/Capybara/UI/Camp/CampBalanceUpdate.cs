using System;
using System.Collections.Generic;

namespace CapybaraRebuild
{
    /// <summary>判定两份营地存档能否只更新余额及其关联控件，避免按命令名猜测服务端实际变更。</summary>
    internal static class CampBalanceUpdate
    {
        /// <summary>仅金币和体力可变。章节、解锁、日常进度或库存发生变化时交给完整重绘。</summary>
        /// <param name="a">之前已显示的完整存档。</param>
        /// <param name="b">本次提交的完整存档。</param>
        internal static bool OnlyBalances(Profile a, Profile b)
        {
            return (a.gold != b.gold || a.stamina != b.stamina)
                && a.highest == b.highest && a.gearLevel == b.gearLevel && a.petId == b.petId && a.forgeLevel == b.forgeLevel
                && a.talentLevel == b.talentLevel && a.bestDay == b.bestDay && a.campChapter == b.campChapter
                && a.chestTabUnlocked == b.chestTabUnlocked && a.damageStatisticsUnlocked == b.damageStatisticsUnlocked
                && a.lastDailyClaim == b.lastDailyClaim && a.activityDate == b.activityDate && a.dailyRewardDate == b.dailyRewardDate
                && a.dungeonTicketDate == b.dungeonTicketDate && a.dailyRewardStage == b.dailyRewardStage
                && a.claimedRewardTowerId == b.claimedRewardTowerId && a.activityPoints == b.activityPoints
                && a.mountId == b.mountId && a.artifactId == b.artifactId
                && Same(a.talentAttributeLevels, b.talentAttributeLevels) && Same(a.activityClaimed, b.activityClaimed)
                && Same(a.ownedRelics, b.ownedRelics) && Same(a.wornEquipment, b.wornEquipment) && Same(a.cleared, b.cleared)
                && Same(a.inventory, b.inventory, SameReward) && Same(a.dungeonTicketsUsed, b.dungeonTicketsUsed, SameReward)
                && Same(a.chapterProgress, b.chapterProgress, (x,y) => x.chapter == y.chapter && x.stage == y.stage && x.attempts == y.attempts)
                && Same(a.equipmentChestProgress, b.equipmentChestProgress,
                    (x,y) => x.id == y.id && x.draws == y.draws && x.freeUses == y.freeUses && x.freeDay == y.freeDay)
                && Same(a.challenges, b.challenges, (x,y) => x.mode == y.mode && x.track == y.track && x.wins == y.wins
                    && x.hasClearIds == y.hasClearIds && Same(x.clearedLevels, y.clearedLevels));
        }

        /// <summary>比较反序列化前后的奖励值。</summary>
        /// <param name="a">之前的奖励或库存条目。</param>
        /// <param name="b">此次提交的条目。</param>
        private static bool SameReward(Reward a, Reward b) => a.id == b.id && a.count == b.count && a.rate == b.rate;

        /// <summary>按存档顺序比较，旧存档中的空字段与空列表保守地当作不同结构。</summary>
        /// <param name="a">旧列表，可以为空。</param>
        /// <param name="b">新列表，可以为空。</param>
        /// <param name="equal">引用类型条目的字段比较器；基础值类型使用默认相等规则。</param>
        private static bool Same<T>(IReadOnlyList<T> a, IReadOnlyList<T> b, Func<T,T,bool> equal = null)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (EqualityComparer<T>.Default.Equals(a[i], b[i])) continue;
                if (equal == null || a[i] is null || b[i] is null || !equal(a[i], b[i])) return false;
            }
            return true;
        }
    }
}
