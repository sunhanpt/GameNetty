using System;
using System.Collections.Generic;
using System.Linq;

namespace CapybaraRebuild
{
    public sealed partial class Adventure
    {
        /// <summary>当前玩法阶段是否使用行进表现。</summary>
        internal bool UsesJourneyMovement => Run != null && !Run.sweep && Run.challengeMode is 0 or 3 or 4 or 6 or 8;

        /// <summary>章节所含的旅途阶段数。</summary>
        public int StageCount => Run.dailyLoop ? Math.Max(ActiveChallenge.rewardStage.Last(), Run.dailySegmentStart + Chapter.totalStage) :
            ActiveChallenge?.waves.Length ?? (Run.sweep ? Chapter.journeyStage : Chapter.totalStage);

        /// <summary>查询指定章节到达过的最高进度。</summary>
        /// <param name="chapter">对应的冒险章节。</param>
        internal int ChapterBestStage(Chapter chapter) => Profile.cleared.Contains(chapter.id) ? chapter.totalStage :
            Profile.chapterProgress.FirstOrDefault(row => row.chapter == chapter.id)?.stage ??
            (chapter.id == 1 && Profile.highest == 1 ? Math.Min(Profile.bestDay, chapter.totalStage) : 0);
        /// <summary>获取章节进度对应的奖励。</summary>
        /// <param name="chapter">对应的冒险章节。</param>
        /// <param name="stage">当前关卡阶段或旅途天数。</param>
        internal Reward[] ChapterRewards(Chapter chapter, int stage)
        {
            int index = Array.IndexOf(chapter.rewardStage, stage);
            if (index < 0 || index >= chapter.dropID.Length) return Array.Empty<Reward>();
            int dropId = chapter.dropID[index];
            return data.drops.ById(dropId)?.rewards ?? Array.Empty<Reward>();
        }

        /// <summary>当前事件资源的地址。</summary>
        public string ResourcePath => Run != null && resources.TryGetValue(Run.resourceId, out var resource) ? resource.path : "";

        /// <summary>本局使用的地图配置。</summary>
        public ChapterMap Map
        {
            get
            {
                int id = ActiveChallenge is Challenge c && c.mapId > 0 ? c.mapId : (Chapter ?? CampChapter)?.mapId ?? 2008;
                return data.maps.ById(id);
            }
        }

        /// <summary>验证章节入口和体力，成功时扣费并创建由指定种子驱动的旅程。</summary>
        /// <param name="chapter">对应的冒险章节。</param>
        /// <param name="seed">用于复现随机序列的种子。</param>
        /// <param name="replayOpening">是否使用可复现的开场流程。</param>
        public bool Start(int chapter, int seed, bool replayOpening = false)
        {
            var row = Available.FirstOrDefault(c => c.id == chapter);
            if (!CanStartChapter(row)) return false;
            Profile.stamina -= row.stamina;
            BeginChapter(row, seed, replayOpening);
            Commit();
            return true;
        }

        /// <summary>生成本局事件队列并保存随机种子；指定重播开局时，将转盘和战斗放在配置的天数。</summary>
        /// <param name="row">读取或显示的记录。</param>
        /// <param name="seed">用于复现随机序列的种子。</param>
        /// <param name="replayOpening">是否使用可复现的开场流程。</param>
        private void BeginChapter(Chapter row, int seed, bool replayOpening)
        {
            int chapter = row.id;
            ProgressForChapter(chapter).attempts++;
            var opening = data.recordedOpening;
            bool replay = replayOpening && opening?.chapter == chapter;
            var queue = BuildQueue(row, seed);
            if (replay)
            {
                MoveEvent(queue, opening.wheelEvent, opening.wheelDay);
                MoveEvent(queue, opening.battleEvent, opening.battleDay);
            }
            var stop = replay ? (day: 0, kind: 0) : PlanOfflineStop(row, queue, seed);
            Save.run = new Run
            {
                chapter = chapter,
                seed = seed,
                phase = Phase.Trail,
                eventQueue = queue,
                replayOpening = replay,
                offlineStopDay = stop.day,
                offlineStopKind = stop.kind
            };
            Run.hp = Player().Stat("HPMax");
            Run.extraStartChoices = Math.Max(0, Player().Stat("GetSkillCountByBegin"));
            Record("踏上旅程。");
            PrepareSkill(SkillOfferOrigin.Begin);
        }

        /// <summary>检查章节扫荡所需的进度与消耗。</summary>
        /// <param name="chapter">对应的冒险章节。</param>
        public bool CanSweep(Chapter chapter) => Run == null && chapter != null &&
            Profile.cleared.Contains(chapter.id) && chapter.journeyStage > 0 && Profile.stamina >= chapter.sweepCost;

        /// <summary>扣除扫荡消耗并结算章节奖励。</summary>
        /// <param name="chapterId">章节配置标识。</param>
        /// <param name="seed">用于复现随机序列的种子。</param>
        public bool Sweep(int chapterId, int seed)
        {
            var chapter = data.chapters.ById(chapterId);
            if (!CanSweep(chapter)) return false;
            var random = new SeededRandom(seed, chapterId, 73);
            int gold = 0;
            var ranges = chapter.journeyGold;
            for (int i = 0; i < chapter.journeyStage; i++)
            {
                if (ranges == null || ranges.Length == 0) break;
                var range = ranges[Math.Min(ranges.Length - 1, i * ranges.Length / chapter.journeyStage)];
                gold += range.min + random.Next(Math.Max(1, range.max - range.min + 1));
            }

            Profile.stamina -= chapter.sweepCost;
            Profile.gold += gold;
            Save.run = new Run
            {
                chapter = chapter.id,
                seed = seed,
                stage = chapter.journeyStage,
                gold = gold,
                sweep = true,
                won = true,
                phase = Phase.Result
            };
            Run.hp = Player().Stat("HPMax");
            AddActivity(CampBalance.SweepActivity);
            Record($"扫荡完成 · 消耗 {chapter.sweepCost} 体力 · 获得 {gold} 金币");
            Commit();
            return true;
        }

        /// <summary>在行进阶段推进一天，记录解锁与进度，按当前章节或挑战选择当天的事件。</summary>
        public void Advance()
        {
            if (Phase != Phase.Trail) return;
            if (Run.dailyLoop && Run.stage == Run.dailySegmentStart + Chapter.totalStage)
            {
                Run.dailySegmentStart = Run.stage;
                Run.dailySegment = Math.Min(Run.dailySegment + 1, data.dailyRoute.Length - 1);
                Run.eventQueue = BuildQueue(Chapter, unchecked(Run.seed + Run.stage));
            }
            Run.stage++;
            RecordCampChestUnlock();
            RecordDamageStatisticsUnlock();
            RecordChapterStage();
            if (ActiveChallenge == null) Profile.bestDay = Math.Max(Profile.bestDay, Run.stage);
            if (!Run.dailyLoop && ActiveChallenge is Challenge challenge)
            {
                StartChallengeBattle(challenge);
                Commit();
                return;
            }
            Run.eventId = Run.eventQueue[Run.stage - Run.dailySegmentStart - 1];
            var kind = types.TryGetValue(Run.eventId, out var row) ? row.kind : 0;
            bool offlineStop = Run.stage == Run.offlineStopDay && (Run.offlineStopKind is 7 or 12) &&
                (kind is 0 or 1) && !Chapter.rewardStage.Contains(Run.stage);

            var random = new SeededRandom(Run.seed, Run.stage, 5);
            Run.pendingWheelRewardId = 0;
            Run.wheelOpened = false;
            if (offlineStop)
            {
                Run.resourceId = Run.wheelId = 0;
                kind = Run.offlineStopKind;
            }
            else
            {
                var candidates = row?.resources.Where(id => resources.TryGetValue(id, out var res) &&
                    (Run.legacyQueue || res.weight > 0)).Select(id => resources.GetById(id)).ToArray() ?? Array.Empty<EventResource>();
                Run.resourceId = random.Weighted(candidates, r => r.weight)?.id ?? 0;
                if (Run.replayOpening && Run.stage == data.recordedOpening.wheelDay)
                    Run.resourceId = data.recordedOpening.wheelResource;
                SetWheel();
                if (kind < 3 && resources.TryGetValue(Run.resourceId, out var eventResource))
                    kind = JourneyResourceKind(eventResource, kind);
            }
            Run.eventKind = kind;
            Run.phase = Phase.Event;
            Run.stat = random.Weighted(data.stats, r => r.weight)?.id ?? 1;
            Record($"抵达第 {Run.stage} 步 · {EventName(kind)}");
            if (!HasWheel)
            {
                if (kind >= 3 && kind <= 5) Record("前方遇到敌人。");
                if (kind == 8) Record("路边有一处可以休息的地方。");
                if (kind == 7) Record("发现一处补给点，可以用旅途金币购买补给。");
                if (kind == 12) Record("水面泛起涟漪，可以在这里垂钓。");
            }
            Commit();
        }

        /// <summary>记录伤害统计功能已达到解锁条件。</summary>
        private void RecordDamageStatisticsUnlock()
        {
            if (data.damageStatisticsUnlock is not StageGate gate) return;
            if (Profile.highest > gate.chapter || Profile.cleared.Contains(gate.chapter) ||
                Run != null && Run.challengeMode == 0 && Run.chapter == gate.chapter && Run.stage >= gate.stage)
                Profile.damageStatisticsUnlocked = true;
        }

        /// <summary>查找指定章节的长期进度记录。</summary>
        /// <param name="chapter">对应的冒险章节。</param>
        private ChapterProgress ProgressForChapter(int chapter)
        {
            var progress = Profile.chapterProgress.FirstOrDefault(row => row.chapter == chapter);
            if (progress != null) return progress;
            progress = new ChapterProgress { chapter = chapter };
            Profile.chapterProgress.Add(progress);
            return progress;
        }

        /// <summary>更新当前章节保存的进度。</summary>
        private void RecordChapterStage()
        {
            if (Run.challengeMode != 0 || Run.sweep) return;
            var progress = ProgressForChapter(Run.chapter);
            progress.stage = Math.Max(progress.stage, Run.stage);
        }

        /// <summary>记录营地宝箱页的解锁状态。</summary>
        private void RecordCampChestUnlock()
        {
            if (Run.chapter == CampBalance.ChestUnlockChapter && Run.challengeMode == 0 && !Run.sweep && Run.stage >= CampBalance.ChestUnlockDay)
                Profile.chestTabUnlocked = true;
        }

        /// <summary>用章节种子生成逐日事件。优先填入分段配置，开局事件和普通事件池只填尚空的天数。</summary>
        /// <param name="chapter">对应的冒险章节。</param>
        /// <param name="seed">用于复现随机序列的种子。</param>
        public static int[] BuildQueue(Chapter chapter, int seed)
        {
            var queue = new int[chapter.totalStage];
            var random = new SeededRandom(seed, 0, 1);
            foreach (var band in chapter.queue)
            {
                var bag = band.entries.SelectMany(x => Enumerable.Repeat(x.id, x.count)).ToList();
                for (int i = bag.Count - 1; i > 0; i--)
                {
                    int other = random.Next(i + 1);
                    (bag[i], bag[other]) = (bag[other], bag[i]);
                }
                for (int stage = band.first; stage <= Math.Min(band.last, queue.Length) && stage - band.first < bag.Count; stage++)
                    queue[stage - 1] = bag[stage - band.first];
            }
            for (int i = 0; i < Math.Min(queue.Length, chapter.startEvent.Length); i++)
                if (queue[i] == 0) queue[i] = chapter.startEvent[i];
            for (int i = 0; i < queue.Length; i++)
                if (queue[i] == 0 && chapter.normalEvent.Length > 0) queue[i] = chapter.normalEvent[random.Next(chapter.normalEvent.Length)];
            return queue;
        }

        /// <summary>在配置允许的普通日期中抽取商店或钓鱼事件，避开奖励日及已有特殊事件；没有候选时返回默认值。</summary>
        /// <param name="chapter">对应的冒险章节。</param>
        /// <param name="queue">需要推进或填充的队列。</param>
        /// <param name="seed">用于复现随机序列的种子。</param>
        private (int day, int kind) PlanOfflineStop(Chapter chapter, int[] queue, int seed)
        {
            var settings = data.offlineJourneyStops;
            if (settings == null || chapter.totalStage < settings.minimumChapterDays) return default;
            int first = Math.Max(settings.firstDay, chapter.startEvent.Length + 1);
            int last = Math.Min(chapter.totalStage - 1, chapter.totalStage * Math.Clamp(settings.lastDayPercent, 0, 100) / 100);
            var candidates = new List<int>();
            for (int day = first; day <= last; day++)
            {
                if (chapter.rewardStage.Contains(day) || !types.TryGetValue(queue[day - 1], out var type) || type.kind > 1) continue;
                if (type.resources?.Any(id => resources.TryGetValue(id, out var resource) && resource.weight > 0 &&
                    (resource.wheelId > 0 || resource.battleGroups?.Length > 0 || JourneyResourceKind(resource, type.kind) != type.kind)) == true) continue;
                candidates.Add(day);
            }
            if (candidates.Count == 0) return default;
            var random = new SeededRandom(seed, chapter.id, 74);
            int kind = settings.fishingMaps?.Contains(chapter.mapId) == true ? 12 : 7;
            return (candidates[random.Next(candidates.Count)], kind);
        }

        /// <summary>解析当前旅途资源的类型。</summary>
        /// <param name="resource">当前事件或资源条目。</param>
        /// <param name="otherwise">主条件不满足时采用的替代值。</param>
        private static int JourneyResourceKind(EventResource resource, int otherwise)
        {
            string path = resource.path?.ToLowerInvariant() ?? "";
            if (path.Contains("fishing")) return 12;
            if (path.Contains("shop")) return 7;
            if (path.Contains("box")) return 9;
            if (path.Contains("rest")) return 8;
            return otherwise;
        }

        /// <summary>推进到下一次旅途事件。</summary>
        /// <param name="queue">需要推进或填充的队列。</param>
        /// <param name="eventId">事件配置标识。</param>
        /// <param name="day">冒险天数或游戏日期。</param>
        private static void MoveEvent(int[] queue, int eventId, int day)
        {
            if (day < 6 || day > Math.Min(queue.Length, 9)) return;
            int index = Array.IndexOf(queue, eventId, 5, Math.Min(queue.Length, 9) - 5);
            if (index >= 0) (queue[day - 1], queue[index]) = (queue[index], queue[day - 1]);
        }
    }
}
