using System;
using System.Collections.Generic;

namespace CapybaraRebuild
{
    public enum Phase { Camp, Trail, Event, Skill, Battle, Result }
    public enum SkillOfferOrigin { Unspecified, Begin, Event, LevelUp }
    public enum JournalFortune { None, Lucky, Great, Unlucky }

    [Serializable]
    public sealed class Profile
    {
        public int gold, highest = 1, stamina = -1, gearLevel, petId, forgeLevel, talentLevel;
        public int[] talentAttributeLevels;
        public int bestDay, campChapter;
        public bool chestTabUnlocked;
        public bool damageStatisticsUnlocked;
        public List<ChallengeProgress> challenges = new List<ChallengeProgress>();
        public List<ChapterProgress> chapterProgress = new List<ChapterProgress>();
        public string lastDailyClaim, activityDate;
        public string dailyRewardDate;
        public string dungeonTicketDate;
        public List<Reward> dungeonTicketsUsed;
        public int dailyRewardStage;
        public int claimedRewardTowerId;
        public int activityPoints;
        public List<int> activityClaimed = new List<int>();
        public int mountId, artifactId;
        public List<int> ownedRelics = new List<int>();
        public int[] wornEquipment;
        public List<EquipmentChestProgress> equipmentChestProgress;
        public List<int> cleared = new List<int>(); public List<Reward> inventory = new List<Reward>();
    }

    [Serializable]
    public sealed class Run
    {
        public int chapter, seed, stage, hp, gold, experience, level = 1, eventId, resourceId, stat, round;
        public int milestoneGold, refundedStamina, monsterId, eventKind, shield, recharge;
        public Phase phase;
        public bool won, skillAtStart, revived, sweep, replayOpening, legacyQueue, wheelOpened;
        public int[] eventQueue;
        public int wheelId, pendingWheelRewardId;
        public int waveIndex, challengeMode, challengeId, extraStartChoices;
        public int challengeOfferId, offerRoundsLeft, offerPicksLeft, challengeOptionType;
        public bool challengeBoxOpened;
        public int offlineStopDay, offlineStopKind;
        public SkillOfferOrigin skillOfferOrigin;
        public int skillRefreshCount;
        public string dailyDate;
        public bool dailyLoop;
        public int dailySegment, dailySegmentStart;
        public List<int> pendingWaves = new List<int>();
        public List<string> eventAttributes = new List<string>();
        public List<int> skills = new List<int>();
        public List<int> choices = new List<int>();
        public List<int> claimed = new List<int>(); public List<Reward> loot = new List<Reward>();
        public List<Fighter> enemies = new List<Fighter>();
        public List<BattleStatistic> battleStatistics = new List<BattleStatistic>();
        public BattleReward pendingBattleReward;
        public List<BattleReward> battleRewards = new List<BattleReward>();
        public List<string> journal = new List<string>();
        public List<int> journalDays = new List<int>();
        public List<JournalFortune> journalFortunes = new List<JournalFortune>();
        public List<JournalModifier> journalModifiers = new List<JournalModifier>();
        public int journalSerial;
    }

    [Serializable] public sealed class Fighter { public string name; public int memberId, slot, hp, maxHp, attack, defense, poison, burn, bleed, poisonTurns, burnTurns, bleedTurns, stunTurns; }
    [Serializable] public sealed class BattleReward { public int day, experience, gold; }
    [Serializable] public sealed class JournalModifier { public int serial; public string attributes, skillName; }

    [Serializable]
    public sealed class Save
    {
        public int version = 1;
        public Profile profile = new Profile();
        public Run run;
    }
}
