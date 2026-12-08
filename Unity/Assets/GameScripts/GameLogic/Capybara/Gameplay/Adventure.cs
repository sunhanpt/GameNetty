using System;
using System.Collections.Generic;
using System.Linq;

namespace CapybaraRebuild
{
    /// <summary>客户端和服务端共用的冒险玩法入口，持有角色档案和当前旅程，通过命令推进状态。</summary>
    public sealed partial class Adventure
    {
        internal const string JournalAttributePrefix = "获得属性加成 · ";
        private readonly GameData data;
        internal CapybaraConfig.CampBalance CampBalance => data.campBalance;
        private CapybaraConfig.BattleBalance BattleBalance => data.battleBalance;
        private CapybaraConfig.JourneyBalance JourneyBalance => data.journeyBalance;
        private AdventureRows<EventType> types => data.events;
        private AdventureRows<EventResource> resources => data.resources;
        private AdventureRows<Member> members => data.members;
        private AdventureRows<Skill> skills => data.builds;
        private readonly Action<Save> persist;
        private readonly Func<DateTime> localDate;
        private AdventureRows<Challenge> challenges => data.challenges;
        public Save Save { get; }
        public Run Run => Save.run;
        public Profile Profile => Save.profile;
        public Chapter Chapter => Run == null ? null : Run.dailyLoop ? data.dailyRoute[Run.dailySegment] :
            data.chapters.ById(Run.chapter);
        public Phase Phase => Run?.phase ?? Phase.Camp;

        public Challenge ActiveChallenge => Run != null && Run.challengeMode != 0 &&
            challenges.TryGetValue((Run.challengeMode, Run.challengeId), out var value) ? value : null;

        /// <summary>将 Unix 毫秒时间戳换算为 UTC+8 的游戏日期，供跨日奖励和客户端展示共用。</summary>
        public static DateTime GameDayAt(long unixMilliseconds) =>
            DateTimeOffset.FromUnixTimeMilliseconds(unixMilliseconds).UtcDateTime.AddHours(8).Date;

        /// <summary>接入配置、存档和可选的持久化回调，并在首次执行命令前补齐存档字段。</summary>
        public Adventure(GameData data, Save save, Action<Save> persist, Func<DateTime> localDate = null)
        {
            this.data = data;
            this.persist = persist;
            this.localDate = localDate ?? (() => DateTime.Today);
            Save = save != null && save.version == 1 && save.profile != null ? save : new Save();
            if (Profile.stamina == -1) Profile.stamina = StaminaLimit;
            RestoreProfile();
            RestoreRun();
            InitializeEquipment();
            RestoreEventQueue();
        }

        private void RestoreProfile()
        {
            Profile.highest = Math.Max(Profile.highest, data.chapters.Keys.Min());
            Profile.challenges ??= new List<ChallengeProgress>();
            var hardProgress = Progress(3, 0);
            if (hardProgress != null && !hardProgress.hasClearIds)
            {
                hardProgress.clearedLevels = data.challengeHeaders.Where(c => c.Mode == 3 && c.LegacyAvailable)
                    .OrderBy(c => c.Level).Take(hardProgress.wins).Select(c => c.Id).ToList();
                hardProgress.hasClearIds = true;
            }
            Profile.chapterProgress ??= new List<ChapterProgress>();
            Profile.ownedRelics ??= new List<int>();
            Profile.activityClaimed ??= new List<int>();
            Profile.cleared ??= new List<int>();
            Profile.inventory ??= new List<Reward>();
        }

        /// <summary>恢复当前旅程，校验章节与挑战仍可用，并补齐战报、奖励和旅途日志的关联数据。</summary>
        private void RestoreRun()
        {
            if (Run != null && (Save.run.chapter <= 0 || Chapter == null)) Save.run = null;
            if (Run != null && Run.challengeMode != 0 && ActiveChallenge == null) Save.run = null;
            if (Run != null) RecordCampChestUnlock();
            RecordDamageStatisticsUnlock();
            if (Run != null)
            {
                Run.battleStatistics ??= new List<BattleStatistic>();
                Run.battleRewards ??= new List<BattleReward>();
                RecordChapterStage();
                Run.pendingWaves ??= new List<int>();
                Run.journal ??= new List<string>();
                Run.journalFortunes ??= new List<JournalFortune>();
                if (Run.journalFortunes.Count > Run.journal.Count)
                    Run.journalFortunes.RemoveRange(Run.journal.Count, Run.journalFortunes.Count - Run.journal.Count);
                while (Run.journalFortunes.Count < Run.journal.Count)
                    Run.journalFortunes.Add(JournalFortune.None);
                Run.journalSerial = Math.Max(Run.journalSerial, Run.journal.Count);
                Run.journalModifiers ??= new List<JournalModifier>();
                if (Run.journalDays?.Count != Run.journal.Count)
                {
                    Run.journalDays = new List<int>(Run.journal.Count);
                    int stage = 0;
                    foreach (string line in Run.journal)
                    {
                        int end = line.StartsWith("抵达第", StringComparison.Ordinal) ? line.IndexOf(" 步", StringComparison.Ordinal) : -1;
                        if (end > 3 && int.TryParse(line.Substring(3, end - 3), out int day)) stage = day;
                        Run.journalDays.Add(stage);
                    }
                }
            }
        }

        /// <summary>修复已有旅程的事件队列，使恢复后的未来天数能够继续按章节配置推进。</summary>
        private void RestoreEventQueue()
        {
            if (Run == null || ActiveChallenge != null || Run.sweep) return;
            if (Run.eventQueue?.Length != Chapter.totalStage)
            {
                Run.eventQueue = BuildQueue(Chapter, Run.seed);
                Run.legacyQueue = true;
                var opening = data.recordedOpening;
                if (Chapter.id == opening.chapter) MoveEvent(Run.eventQueue, opening.battleEvent, opening.battleDay);
                if (Run.phase == Phase.Event) SetWheel();
            }
            else
            {
                // Repair only upcoming early days whose explicit band was shadowed by the old start-event fill.
                int end = Math.Min(Chapter.startEvent.Length, Run.eventQueue.Length);
                int[] configured = null;
                for (int i = Math.Max(0, Run.stage); i < end; i++)
                {
                    if (Run.eventQueue[i] != Chapter.startEvent[i]) continue;
                    configured ??= BuildQueue(Chapter, Run.seed);
                    Run.eventQueue[i] = configured[i];
                }
            }
        }

        internal int ChangeCount { get; private set; }

        /// <summary>递增变化计数，通知命令分派器本次操作已生效，并调用创建 Adventure 时提供的保存回调。</summary>
        private void Commit()
        {
            ChangeCount++;
            persist?.Invoke(Save);
        }
    }
}
