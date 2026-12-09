using System;
using System.Collections.Generic;
using System.Linq;

namespace CapybaraRebuild
{
    /// <summary>客户端和服务端共用的冒险玩法入口，持有角色档案和当前旅程，通过命令推进状态。</summary>
    public sealed partial class Adventure
    {
        /// <summary>日志中识别属性变化条目的前缀。</summary>
        internal const string JournalAttributePrefix = "获得属性加成 · ";
        /// <summary>本局使用的玩法配置目录。</summary>
        private readonly GameData data;
        /// <summary>营地数值规则。</summary>
        internal CapybaraConfig.CampBalance CampBalance => data.campBalance;
        /// <summary>战斗数值规则。</summary>
        private CapybaraConfig.BattleBalance BattleBalance => data.battleBalance;
        /// <summary>旅途进度与奖励规则。</summary>
        private CapybaraConfig.JourneyBalance JourneyBalance => data.journeyBalance;
        /// <summary>按标识查询旅途事件类型的配置。</summary>
        private AdventureRows<EventType> types => data.events;
        /// <summary>事件可使用的资源配置。</summary>
        private AdventureRows<EventResource> resources => data.resources;
        /// <summary>战斗成员配置。</summary>
        private AdventureRows<Member> members => data.members;
        /// <summary>可供本局构筑选择的技能配置。</summary>
        private AdventureRows<Skill> skills => data.builds;
        /// <summary>玩法状态变更后的持久化回调。</summary>
        private readonly Action<Save> persist;
        /// <summary>提供玩法日期的时钟，供每日结算使用。</summary>
        private readonly Func<DateTime> localDate;
        /// <summary>挑战关卡配置。</summary>
        private AdventureRows<Challenge> challenges => data.challenges;
        /// <summary>本玩家的存档根对象。</summary>
        public Save Save { get; }
        /// <summary>当前冒险过程；在营地可为空。</summary>
        public Run Run => Save.run;
        /// <summary>跨局保留的角色养成与物品。</summary>
        public Profile Profile => Save.profile;
        /// <summary>当前旅程对应的章节配置。</summary>
        public Chapter Chapter => Run == null ? null : Run.dailyLoop ? data.dailyRoute[Run.dailySegment] :
            data.chapters.ById(Run.chapter);
        /// <summary>当前允许执行哪些交互的玩法阶段。</summary>
        public Phase Phase => Run?.phase ?? Phase.Camp;

        /// <summary>当前运行的挑战关卡。</summary>
        public Challenge ActiveChallenge => Run != null && Run.challengeMode != 0 &&
            challenges.TryGetValue((Run.challengeMode, Run.challengeId), out var value) ? value : null;

        /// <summary>将 Unix 毫秒时间戳换算为 UTC+8 的游戏日期，供跨日奖励和客户端展示共用。</summary>
        /// <param name="unixMilliseconds">自 Unix 纪元起的毫秒数。</param>
        public static DateTime GameDayAt(long unixMilliseconds) =>
            DateTimeOffset.FromUnixTimeMilliseconds(unixMilliseconds).UtcDateTime.AddHours(8).Date;

        /// <summary>接入配置、存档和可选的持久化回调，并在首次执行命令前补齐存档字段。</summary>
        /// <param name="data">调用方提供的输入数据。</param>
        /// <param name="save">包含长期档案与当前冒险的存档。</param>
        /// <param name="persist">状态变更后使用的持久化回调。</param>
        /// <param name="localDate">提供游戏日期的委托。</param>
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

        /// <summary>从存档恢复长期养成数据，供营地界面读取。</summary>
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

        /// <summary>状态修改计数，用于判断命令是否实际生效。</summary>
        internal int ChangeCount { get; private set; }

        /// <summary>递增变化计数，通知命令分派器本次操作已生效，并调用创建 Adventure 时提供的保存回调。</summary>
        private void Commit()
        {
            ChangeCount++;
            persist?.Invoke(Save);
        }
    }
}
