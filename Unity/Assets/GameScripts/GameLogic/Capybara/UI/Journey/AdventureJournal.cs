using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CapybaraRebuild
{
    public sealed partial class AdventureScreen
    {
        /// <summary>日志正文颜色。</summary>
        private static readonly Color JournalText = Tint(0x282231);
        /// <summary>日志次要说明的颜色。</summary>
        private static readonly Color JournalMuted = Tint(0xF1EAF8);
        /// <summary>日志正向变化的强调色。</summary>
        private static readonly Color JournalGreen = Tint(0x28725D);
        /// <summary>好运事件的强调色。</summary>
        private static readonly Color JournalLucky = Tint(0x24688D);
        /// <summary>大吉事件的强调色。</summary>
        private static readonly Color JournalGreat = Tint(0xA25338);
        /// <summary>警示文字的强调色。</summary>
        private static readonly Color JournalCoral = Tint(0xA1364A);
        /// <summary>感悟条目的强调色。</summary>
        private static readonly Color JournalInsight = Tint(0x634D86);
        /// <summary>判断正在跟随最新日志时允许的底部距离。</summary>
        private const float JournalBottomTolerance = 12;
        /// <summary>运势条滚动的时长。</summary>
        private const float FortuneReelRollTime = 1.50f;
        /// <summary>最终运势结果保持的时长。</summary>
        private const float FortuneReelHoldTime = .30f;
        /// <summary>滚动及停留阶段的结束时刻。</summary>
        private const float FortuneReelEnd = FortuneReelRollTime + FortuneReelHoldTime;
        /// <summary>日志文字使用的字体。</summary>
        private Font journalFont;
        /// <summary>扫光、脉冲及公告效果复用的纹理。</summary>
        private Texture2D journalSweepTexture, journalPulseTexture, journalAnnouncementTexture;
        /// <summary>日志中属性与事件符号对应的美术资源。</summary>
        private readonly Dictionary<JournalSymbol, Sprite> journalSymbols = new Dictionary<JournalSymbol, Sprite>();
        /// <summary>日志展示使用的故事条目。</summary>
        private readonly List<(Text caption, LayoutElement layout, int footerHeight)> journalStories =
            new List<(Text caption, LayoutElement layout, int footerHeight)>();
        /// <summary>当前界面正在显示的冒险记录。</summary>
        private Run journalRun;
        /// <summary>已经展示到的日志序号。</summary>
        private int journalPresentedSerial;
        /// <summary>上次绘制对应的旅途天数。</summary>
        private int journalRenderedDay;
        /// <summary>上次绘制的玩法阶段。</summary>
        private Phase journalRenderedPhase;
        /// <summary>日志视图已构建与自动跟随最新内容的标记。</summary>
        private bool journalViewBuilt, journalFollowLatest = true;
        /// <summary>玩家是否手动滚动过日志。</summary>
        private bool journalScrollTouched;
        /// <summary>玩家当前的日志阅读位置。</summary>
        private float journalReadOffset;
        /// <summary>正在播放的日志入场演出。</summary>
        private Coroutine journalEntrance;
        /// <summary>当前日志交互对应的动作。</summary>
        private Button journalAction;
        /// <summary>运势印章的显示层。</summary>
        private RectTransform journalSealLayer;
        /// <summary>奖励飞向属性栏时的显示层。</summary>
        private RectTransform journalTransferLayer;
        /// <summary>日志演出前用于对比的角色数值。</summary>
        private JourneyStats? journalPreviousStats;
        /// <summary>显示行进进度的填充图像。</summary>
        private Image journalTravelFill;

        /// <summary>决定日志卡片的样式和入场演出。</summary>
        private enum JournalCardKind { Story, Setback, Fortune, GreatFortune, Victory, Skill }
        /// <summary>日志中用来标记属性或事件的符号类型。</summary>
        private enum JournalSymbol { Warning, Fortune, GreatFortune, Victory, Skill, Experience, Gold, Attack, Defence, Health, Change }

        /// <summary>记录日志演出时用于前后对比的一组角色属性。</summary>
        private struct JourneyStats
        {
            /// <summary>快照中的等级、经验、升阶经验、生命上限、攻击和防御。</summary>
            public readonly int level, experience, nextExperience, maxHp, attack, defence;
            /// <summary>快照中的当前生命。</summary>
            public int hp;

            /// <summary>保存日志动画开始时的角色数值。</summary>
            /// <param name="adventure">承载本局状态与规则的冒险实例。</param>
            public JourneyStats(Adventure adventure)
            {
                var run = adventure.Run;
                var player = adventure.Player();
                level = run.level;
                experience = run.experience;
                nextExperience = adventure.NextExperience;
                hp = run.hp;
                maxHp = player.Stat("HPMax");
                attack = player.Stat("Attack");
                defence = player.Stat("Defence");
            }
        }

        /// <summary>一条日志从入场到明细展示所需的节点与计时。</summary>
        private sealed class JournalEntrance
        {
            /// <summary>日志条目容器与主体内容。</summary>
            public RectTransform row, body;
            /// <summary>条目中的警示文字节点。</summary>
            public Image warningLine;
            /// <summary>控制该条详情或条目渐显的组件。</summary>
            public CanvasGroup group;
            /// <summary>运势或事件徽章。</summary>
            public CanvasGroup badge;
            /// <summary>参与滚动表现的故事内容。</summary>
            public Text rollingStory;
            /// <summary>运势滚动容器。</summary>
            public RectTransform reel;
            /// <summary>依次展示的运势候选条目。</summary>
            public Text[] reelEntries;
            /// <summary>该日志逐项揭示的明细。</summary>
            public JournalDetail[] details;
            /// <summary>日志卡片的展示类别。</summary>
            public JournalCardKind kind;
            /// <summary>正在播放的印章效果。</summary>
            public JournalSealEffect effect;
            /// <summary>本条日志的公告显示节点。</summary>
            public (CanvasGroup group, RectTransform label, RawImage glow, RectTransform[] glints) announcement;
            /// <summary>演出开始时间与日志滚动的起点、终点和时长。</summary>
            public float startTime, scrollFrom, scrollTo, scrollDuration;
            /// <summary>此卡片是否采用大吉表现。</summary>
            public bool Great => kind == JournalCardKind.GreatFortune;
            /// <summary>此卡片是否采用感悟表现。</summary>
            public bool Insight => kind == JournalCardKind.Skill;
            /// <summary>该条目是否需要展示印章。</summary>
            public bool HasSeal => Great || Insight || kind == JournalCardKind.Fortune;
            /// <summary>徽章到位的时间。</summary>
            public float BadgeArrival => rollingStory != null ? FortuneReelEnd + .10f : Great ? .90f : .54f;
            /// <summary>明细开始出现的时间。</summary>
            public float DetailStart => HasSeal ? BadgeArrival + .10f : .14f;
            /// <summary>印章所用的符号。</summary>
            public JournalSymbol SealSymbol => Insight ? JournalSymbol.Skill : Great ? JournalSymbol.GreatFortune : JournalSymbol.Fortune;
            /// <summary>印章发光表现使用的色值或样式。</summary>
            public Color SealLight => Insight ? Tint(0xB88AFC) : Great ? Tint(0xFF525C) : Tint(0x58BFFF);
        }

        /// <summary>保存运势印章及扫光、脉冲等效果节点。</summary>
        private sealed class JournalSealEffect
        {
            /// <summary>印章扫光、回声与脉冲的图形。</summary>
            public RawImage sweep, echo, pulse;
            /// <summary>印章特效层与印章主体。</summary>
            public RectTransform layer, token;
            /// <summary>印章主体的透明度控制。</summary>
            public CanvasGroup tokenOpacity;
        }

        /// <summary>保存一项属性变化明细及其展示节点。</summary>
        private readonly struct JournalDetail
        {
            /// <summary>控制该条详情或条目渐显的组件。</summary>
            public readonly CanvasGroup group;
            /// <summary>明细中属性名称与变更值。</summary>
            public readonly string attribute, value;
            /// <summary>该次属性变化是否为负向。</summary>
            public readonly bool negative;

            /// <summary>记录日志条目的属性变化或技能说明。</summary>
            /// <param name="group">当前条目的分组。</param>
            /// <param name="attribute">需要查询或修改的属性。</param>
            /// <param name="value">当前操作需要读取或应用的值。</param>
            /// <param name="negative">是否按负向数值变化展示。</param>
            public JournalDetail(CanvasGroup group, string attribute, string value, bool negative)
            {
                this.group = group;
                this.attribute = attribute;
                this.value = value;
                this.negative = negative;
            }
        }

        /// <summary>保存一次奖励从日志移动到属性栏的演出状态。</summary>
        private sealed class JournalTransfer
        {
            /// <summary>奖励飞行的起点控件、目标控件及移动中的图形。</summary>
            public RectTransform source, target, visual;
            /// <summary>飞行动画的起始位置。</summary>
            public Vector2 origin;
            /// <summary>本次飞行开始的时间。</summary>
            public float start;
            /// <summary>飞行动画对应的数值变化。</summary>
            public string value;
            /// <summary>飞行元素的颜色。</summary>
            public Color color;
            /// <summary>本次飞行是否已开始。</summary>
            public bool started;
        }

        /// <summary>更新当前旅程的逐日日志。</summary>
        /// <param name="run">本次旅程的运行状态。</param>
        private void DrawJourneyJournal(Run run)
        {
            var journal=ui.MountContent(ViewPrefab(AdventureViewId.JourneyJournal), overlay);
            journalScroll = UiChild(journal,"Scroll").GetComponent<ScrollRect>();
            var trigger = journalScroll.GetComponent<EventTrigger>();
            foreach (var gesture in new[] { EventTriggerType.BeginDrag, EventTriggerType.Scroll })
            {
                var entry = new EventTrigger.Entry { eventID = gesture };
                entry.callback.AddListener(_ => journalScrollTouched = true);
                trigger.triggers.Add(entry);
            }
            journalViewBuilt = false;
            UpdateJournal(run);
        }

        /// <summary>保存玩家阅读日志时的滚动位置。</summary>
        private void SaveJournalScroll()
        {
            if (journalScroll == null) return;
            if (journalEntrance != null)
            {
                StopCoroutine(journalEntrance);
                journalEntrance = null;
                FinishJournalPresentation();
            }
            if (journalScrollTouched)
            {
                journalFollowLatest = IsJournalAtLatest();
            }
            journalReadOffset = Mathf.Max(0, journalScroll.content.anchoredPosition.y);
        }

        /// <summary>判断阅读位置是否已经靠近日志末尾。</summary>
        private bool IsJournalAtLatest() => JournalExtent(journalScroll) -
            journalScroll.content.anchoredPosition.y <= JournalBottomTolerance;

        /// <summary>计算当前日志可滚动的范围。</summary>
        /// <param name="scroll">当前滚动控件或滚动状态。</param>
        private static float JournalExtent(ScrollRect scroll) => Mathf.Max(0, scroll.content.rect.height - scroll.viewport.rect.height);

        /// <summary>将阅读位置移动到指定偏移。</summary>
        /// <param name="scroll">当前滚动控件或滚动状态。</param>
        /// <param name="offset">相对于基准位置的偏移。</param>
        /// <param name="extent">可用的最大范围。</param>
        private static void SetJournalOffset(ScrollRect scroll, float offset, float extent) =>
            scroll.verticalNormalizedPosition = extent > 0 ? 1 - Mathf.Clamp01(offset / extent) : 0;

        /// <summary>在跟随模式下将最新条目移入视野。</summary>
        private void FollowLatestJournal()
        {
            journalFollowLatest = true;
            journalScrollTouched = false;
            if (journalScroll == null) return;
            journalScroll.StopMovement();
            journalScroll.verticalNormalizedPosition = 0;
        }

        /// <summary>更新日志条目及其进行中的演出。</summary>
        /// <param name="run">本次旅程的运行状态。</param>
        private void UpdateJournal(Run run)
        {
            if (journalScroll == null) return;
            bool sameRun = journalRun == run;
            int serial = run.journalSerial;
            if (journalViewBuilt && sameRun && journalRenderedDay == run.stage && journalRenderedPhase == run.phase)
            {
                int appended = serial - journalPresentedSerial;
                if (appended == 0 || !run.journal.Skip(Math.Max(0, run.journal.Count - appended)).Any(IsVisibleJournalMessage))
                {
                    journalPresentedSerial = serial;
                    return;
                }
            }

            if (journalViewBuilt) SaveJournalScroll();
            int previousSerial = sameRun ? journalPresentedSerial : serial;
            float offset = sameRun ? journalReadOffset : 0;
            bool follow = !sameRun || journalFollowLatest;
            bool choosingSkill = run.phase == Phase.Skill;
            bool canReveal = !choosingSkill && run.phase != Phase.Result;
            journalRun = run;
            // Hold new entries until the skill selection overlay is closed.
            journalPresentedSerial = choosingSkill ? previousSerial : serial;
            journalRenderedDay = run.stage;
            journalRenderedPhase = run.phase;
            journalViewBuilt = true;
            journalFollowLatest = follow;
            journalScrollTouched = false;

            var list = journalScroll.content;
            journalStories.Clear();
            foreach (Transform child in list)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }

            var incoming = new List<JournalEntrance>();
            int rowDay = -1;
            for (int index = 0; index < run.journal.Count; index++)
            {
                string message = run.journal[index];
                if (!IsVisibleJournalMessage(message)) continue;
                int day = run.journalDays[index];
                bool mainEntry = day != rowDay;
                if (mainEntry) DrawJournalDay(list, day);
                rowDay = day;
                var battle = message == "战斗胜利。" ? run.battleRewards.FirstOrDefault(reward => reward.day == day) : null;
                var fortune = index < run.journalFortunes.Count ? run.journalFortunes[index] : JournalFortune.None;
                int entrySerial = serial - run.journal.Count + index + 1;
                var details = run.journalModifiers.Find(modifier => modifier.serial == entrySerial);
                bool reveal = canReveal && entrySerial > previousSerial && follow;
                var entry = DrawJournalCard(list, message, fortune, battle, details, reveal, mainEntry);
                if (reveal) incoming.Add(entry);
            }

            if (run.stage > 0 && rowDay != run.stage)
            {
                DrawJournalDay(list, run.stage);
                DrawJournalCard(list, Adventure.EventName(run.eventKind), JournalFortune.None, null);
            }

            LayoutJournalStories();
            Canvas.ForceUpdateCanvases();
            journalScroll.StopMovement();
            float extent = JournalExtent(journalScroll);
            float start = Mathf.Clamp(offset, 0, extent);
            if (incoming.Count == 0)
            {
                SetJournalOffset(journalScroll, follow && !choosingSkill ? extent : start, extent);
            }
            else
            {
                SetJournalOffset(journalScroll, start, extent);
                journalEntrance = StartCoroutine(AnimateJournal(journalScroll, incoming, start, extent));
            }
        }

        /// <summary>重新排列日志中的故事与详情节点。</summary>
        private void LayoutJournalStories()
        {
            var list = journalScroll.content;
            // Resolve the row widths before measuring wrapped text at the current canvas scale.
            LayoutRebuilder.ForceRebuildLayoutImmediate(list);
            foreach (var (caption, layout, footerHeight) in journalStories)
                layout.preferredHeight = Mathf.Max(56, Mathf.Ceil(caption.preferredHeight + 34)) + footerHeight;
            LayoutRebuilder.ForceRebuildLayoutImmediate(list);
        }

        /// <summary>筛选需要作为可见条目展示的日志消息。</summary>
        /// <param name="message">要显示或返回的消息。</param>
        private static bool IsVisibleJournalMessage(string message) =>
            !string.IsNullOrEmpty(message) &&
            !message.StartsWith("回合 ", StringComparison.Ordinal) &&
            !message.StartsWith("抵达第", StringComparison.Ordinal);

        /// <summary>插入按冒险天数分隔的标题。</summary>
        /// <param name="list">承载或保存条目的列表。</param>
        /// <param name="day">冒险天数或游戏日期。</param>
        private void DrawJournalDay(RectTransform list, int day)
        {
            var heading = Row(list, 32);
            heading.name = "Journey day " + day;
            heading.GetComponent<Image>().color = Color.clear;
            var date = MountText(heading, "Journal/DrawJournalDay/date", value: day > 0 ? $"第{day}天" : "启程", selectedFont: JournalFont());
            var line = MountPart(heading, "Journal/DrawJournalDay/line");
            line.offsetMin = new Vector2(date.preferredWidth + 15, 0);
        }

        /// <summary>将一条日志绑定到相应样式的卡片。</summary>
        /// <param name="list">承载或保存条目的列表。</param>
        /// <param name="message">要显示或返回的消息。</param>
        /// <param name="fortune">本事件记录的运势。</param>
        /// <param name="battle">本条日志需要展示的战斗奖励。</param>
        /// <param name="details">需要依次展示的明细。</param>
        /// <param name="reveal">是否播放揭示演出。</param>
        /// <param name="mainEntry">当前页面的主入口。</param>
        private JournalEntrance DrawJournalCard(RectTransform list, string message, JournalFortune fortune, BattleReward battle,
            JournalModifier details = null, bool reveal = false, bool mainEntry = false)
        {
            bool oldAttributeLine = message.StartsWith(Adventure.JournalAttributePrefix, StringComparison.Ordinal);
            string attributes = details?.attributes;
            if (attributes == null && oldAttributeLine) attributes = message.Substring(Adventure.JournalAttributePrefix.Length);
            if (battle != null) attributes = $"Experience={battle.experience}|Gold={battle.gold}";
            var modifiers = JournalModifierLabels(attributes).ToList();
            string skillName = details?.skillName;
            const string learnedPrefix = "习得「", learnedSuffix = "」。";
            if (string.IsNullOrEmpty(skillName) && message.StartsWith(learnedPrefix, StringComparison.Ordinal) &&
                message.EndsWith(learnedSuffix, StringComparison.Ordinal))
                skillName = message.Substring(learnedPrefix.Length, message.Length - learnedPrefix.Length - learnedSuffix.Length);
            bool hasSkill = !string.IsNullOrEmpty(skillName);
            if (hasSkill) modifiers.Add((null, null, skillName, false));
            var kind = fortune switch
            {
                JournalFortune.Unlucky => JournalCardKind.Setback,
                JournalFortune.Lucky => JournalCardKind.Fortune,
                JournalFortune.Great => JournalCardKind.GreatFortune,
                _ when message == "战斗胜利。" => JournalCardKind.Victory,
                _ when hasSkill => JournalCardKind.Skill,
                _ => JournalCardKind.Story
            };
            var (faceColor, edgeColor, accent, badge, emblem) = kind switch
            {
                JournalCardKind.Setback => (0xF9E4E3, 0x693446, JournalCoral, "运气不佳", (JournalSymbol?)JournalSymbol.Warning),
                JournalCardKind.Fortune => (0xE3F2F8, 0x4F8BAC, JournalLucky, "小吉", JournalSymbol.Fortune),
                JournalCardKind.GreatFortune => (0xFFF0DA, 0xB56A45, JournalGreat, "大吉", JournalSymbol.GreatFortune),
                JournalCardKind.Victory => (0xE8EDF4, 0x3C5676, Tint(0x3E5E81), null, JournalSymbol.Victory),
                JournalCardKind.Skill => (0xEDE6F6, 0x5B467D, JournalInsight, "领悟", JournalSymbol.Skill),
                _ => (0xF4F0EC, 0x534957, Tint(0x665768), null, null)
            };
            int metricCount = modifiers.Count - (hasSkill ? 1 : 0);
            int metricRows = (metricCount + 1) / 2;
            int detailRows = metricRows + (hasSkill ? 1 : 0);
            bool badgeInFooter = kind == JournalCardKind.Setback || kind == JournalCardKind.Fortune || kind == JournalCardKind.GreatFortune;
            int footerRows = badgeInFooter ? Math.Max(1, detailRows) : detailRows;
            int modifierHeight = footerRows == 0 ? 0 : footerRows * 30 + 6;
            var row = Row(list, 54);
            row.name = kind switch
            {
                JournalCardKind.Setback => "Unfavorable journey entry",
                JournalCardKind.Fortune => "Lucky fortune entry",
                JournalCardKind.GreatFortune => "Great fortune entry",
                JournalCardKind.Victory => "Victory journey entry",
                JournalCardKind.Skill => "Skill journey entry",
                _ => "Journey entry"
            };
            row.GetComponent<Image>().color = Color.clear;
            var border = MountPanel(row, "Journal/DrawJournalCard/border", color: Tint(edgeColor));
            var body = MountPanel(border, "Journal/DrawJournalCard/body", color: Tint(faceColor));
            bool hasStoryIcon = emblem.HasValue && badge == null;
            string content = kind == JournalCardKind.Victory ? "战斗胜利" : hasSkill ? "习得技能" : message;
            if (modifiers.Count > 0)
            {
                if (oldAttributeLine) content = "属性变化";
                else if (message.StartsWith("好运转盘 · ", StringComparison.Ordinal)) content = "转盘结算";
            }
            if (hasStoryIcon)
            {
                var seal = MountPanel(body, "Journal/DrawJournalCard/seal", color: accent);
                JourneySymbolAt(seal, emblem.Value, Color.white, .5f, .5f, 21);
            }
            var story = InstantiateUi(hasStoryIcon ? "Widgets/JournalStoryWithIcon" :
                badge != null && !badgeInFooter ? "Widgets/JournalStoryWithBadge" : "Widgets/JournalStory", body);
            story.offsetMin += Vector2.up * modifierHeight;
            var caption = MountText(story, "Journal/DrawJournalCard/caption", value: content, selectedFont: JournalFont());
            journalStories.Add((caption, row.GetComponent<LayoutElement>(), modifierHeight));
            float contentWidth = (journalScroll.viewport.rect.width - 10) * .988f - 4;
            CanvasGroup badgeGroup = null;
            float badgeWidth = 0;
            if (badge != null)
            {
                var marker = InstantiateUi(kind == JournalCardKind.Setback ? "Widgets/JournalBadgeWide" :
                    badgeInFooter ? "Widgets/JournalBadge" : "Widgets/JournalInsightBadge", body);
                marker.GetComponent<Image>().color = accent;
                badgeWidth = marker.sizeDelta.x;
                JourneySymbolAt(marker, emblem.Value, Color.white, 0, .5f, 16, 15);
                MountText(marker, "Journal/DrawJournalCard/label", value: badge, selectedFont: JournalFont());
                if (reveal) badgeGroup = marker.GetComponent<CanvasGroup>();
            }
            if (footerRows > 0)
            {
                var footer = MountPanel(body, "Journal/DrawJournalCard/footer", color: new Color(accent.r, accent.g, accent.b, .20f));
                footer.anchoredPosition += Vector2.up * modifierHeight;
            }

            var groups = reveal && modifiers.Count > 0 ? new JournalDetail[modifiers.Count] : Array.Empty<JournalDetail>();
            float chipLeft = 0;
            float footerWidth = Mathf.Max(1, contentWidth * (1 - 2 * story.anchorMin.x) - (badgeInFooter ? badgeWidth + 8 : 0));
            float maxMetricWidth = Mathf.Max(1, (footerWidth - 8) * .5f);
            for (int i = 0; i < modifiers.Count; i++)
            {
                var (attribute, label, value, negative) = modifiers[i];
                bool secondColumn = label != null && i % 2 == 1;
                int detailRow = label == null ? metricRows : i / 2;
                float bottom = 12 + 30 * (detailRows - detailRow - 1);
                if (!secondColumn) chipLeft = 0;
                var chip = MountPanel(body, "Journal/DrawJournalCard/chip", color: Color.Lerp(accent, JournalText, .60f));
                var (symbol, glyphColor) = JournalMetricSymbol(attribute);
                JourneySymbolAt(chip, symbol, glyphColor, 0, .5f, 16, 15);
                float chipWidth;
                if (reveal) groups[i] = new JournalDetail(chip.GetComponent<CanvasGroup>(), attribute, value, negative);
                if (label == null)
                {
                    var skill = MountText(chip, "Journal/DrawJournalCard/skill", value: value, selectedFont: JournalFont());
                    chipWidth = Mathf.Min(footerWidth, skill.preferredWidth + 39);
                }
                else
                {
                    var metric = MountText(chip, "Journal/DrawJournalCard/metric", value: label, selectedFont: JournalFont());
                    var amount = MountText(chip, "Journal/DrawJournalCard/amount", value: value, color: negative ? Tint(0xFFB6AA) : Tint(0xADF1D5), selectedFont: JournalFont());
                    float labelWidth = Mathf.Ceil(metric.preferredWidth);
                    chipWidth = Mathf.Min(maxMetricWidth, labelWidth + Mathf.Ceil(amount.preferredWidth) + 45);
                    float valueStart = Mathf.Max(31, chipWidth - Mathf.Ceil(amount.preferredWidth) - 10);
                    metric.rectTransform.offsetMax = new Vector2(-Mathf.Max(9, chipWidth - valueStart + 6), 0);
                    amount.rectTransform.offsetMin = new Vector2(valueStart, 0);
                }
                float chipHeight = chip.sizeDelta.y;
                chip.offsetMin = new Vector2(chipLeft, bottom);
                chip.offsetMax = new Vector2(chipLeft + chipWidth, bottom + chipHeight);
                chipLeft += chipWidth + 8;
            }

            return new JournalEntrance
            {
                row = row, body = body, badge = badgeGroup, details = groups, kind = kind,
                rollingStory = reveal && mainEntry && fortune == JournalFortune.Great ? caption : null
            };
        }

        /// <summary>截取用于数值过渡的角色属性。</summary>
        private JourneyStats ReadJournalStats() => new JourneyStats(game);

        /// <summary>在界面显示指定时刻的属性值。</summary>
        /// <param name="stats">本次使用的角色属性快照。</param>
        private void ShowJournalStats(JourneyStats stats)
        {
            displayedMaxHp = stats.maxHp;
            targetHp = stats.hp;
            healthChangeElapsed = HealthChangeDuration;
            UpdateJourneyHealth(stats.hp);
            experienceCaption.text = "等级" + stats.level;
            experienceFill.fillAmount = stats.experience / (float)Math.Max(1, stats.nextExperience);
            attackCaption.text = stats.attack.ToString();
            defenceCaption.text = stats.defence.ToString();
        }

        /// <summary>结束当前日志演出并同步最终显示状态。</summary>
        private void FinishJournalPresentation()
        {
            if (journalTransferLayer != null)
            {
                journalTransferLayer.gameObject.SetActive(false);
                Destroy(journalTransferLayer.gameObject);
                journalTransferLayer = null;
            }
            if (journalSealLayer != null)
            {
                journalSealLayer.gameObject.SetActive(false);
                Destroy(journalSealLayer.gameObject);
                journalSealLayer = null;
            }
            if (journalPreviousStats.HasValue)
            {
                journalPreviousStats = null;
                if (game.Run != null && healthCaption != null) ShowJournalStats(ReadJournalStats());
            }
            if (journalAction != null) journalAction.interactable = true;
        }

        /// <summary>将日志中记录的属性变化转换为展示标签。</summary>
        /// <param name="attributes">本次参与计算的属性集合。</param>
        private static IEnumerable<(string attribute, string label, string value, bool negative)> JournalModifierLabels(string attributes)
        {
            if (string.IsNullOrEmpty(attributes)) yield break;
            foreach (string term in attributes.Split('|'))
            {
                var pair = term.Split('=');
                if (pair.Length != 2 || !float.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float amount) ||
                    float.IsNaN(amount) || float.IsInfinity(amount) || amount == 0) continue;
                string key = pair[0].Trim();
                bool percentage = key.EndsWith("%", StringComparison.Ordinal);
                string attribute = key.TrimEnd('%');
                string label = attribute switch
                {
                    "Attack" => "攻击",
                    "Defence" or "Defense" => "防御",
                    "HPMax" => "生命上限",
                    "HP" => "当前生命",
                    "Gold" => "金币",
                    "Experience" => "经验",
                    _ => key.TrimEnd('%')
                };
                string signed = (amount < 0 ? "−" : "+") + Math.Abs(amount).ToString("0.##", CultureInfo.InvariantCulture);
                yield return (attribute, label, percentage ? signed + "%" : signed, amount < 0);
            }
        }

        /// <summary>选择当前日志类型使用的强调色。</summary>
        /// <param name="kind">决定本次处理分支的类别。</param>
        private static Color JournalAccent(JournalCardKind kind) => kind switch
        {
            JournalCardKind.Fortune => JournalLucky,
            JournalCardKind.GreatFortune => JournalGreat,
            _ => JournalInsight
        };

        /// <summary>获取属性条目使用的图标。</summary>
        /// <param name="attribute">需要查询或修改的属性。</param>
        private static (JournalSymbol symbol, Color tint) JournalMetricSymbol(string attribute) => attribute switch
        {
            "Experience" => (JournalSymbol.Experience, Tint(0xBEE0F9)),
            "Gold" => (JournalSymbol.Gold, Tint(0xFBDD9E)),
            "Attack" => (JournalSymbol.Attack, Tint(0xF2C0A7)),
            "Defence" or "Defense" => (JournalSymbol.Defence, Tint(0xAACFFC)),
            "HP" or "HPMax" => (JournalSymbol.Health, Tint(0xF8ADC1)),
            null => (JournalSymbol.Skill, Tint(0xE3C7FF)),
            _ => (JournalSymbol.Change, Tint(0xE0D4E8))
        };

        /// <summary>取得指定位置的旅途图标。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="symbol">需要显示的事件或属性符号。</param>
        /// <param name="tint">叠加到图像或顶点的颜色。</param>
        /// <param name="x">横向位置或偏移。</param>
        /// <param name="y">纵向位置或偏移。</param>
        /// <param name="size">目标元素的尺寸。</param>
        /// <param name="offsetX">水平方向的偏移。</param>
        private RectTransform JourneySymbolAt(RectTransform parent, JournalSymbol symbol, Color tint,
            float x, float y, float size, float offsetX = 0)
        {
            if (!journalSymbols.TryGetValue(symbol, out var sprite))
            {
                string rows = symbol switch
                {
                    JournalSymbol.Warning      => "....#..../...###.../..##.##../..##.##../.###.###./.###.###./####.####/#########/.........",
                    JournalSymbol.Fortune      => "....#..../...###.../..#####../.#######./#########/.#######./..#####../...###.../....#....",
                    JournalSymbol.GreatFortune => "....#..../....#..../##.###.##/.#######./#########/.#######./##.###.##/....#..../....#....",
                    JournalSymbol.Victory      => ".......##/......###/.....###./....###../...###.../###.#..../#####..../.###...../..#......",
                    JournalSymbol.Skill        => "........./####.####/#..###..#/#...#...#/#...#...#/#...#...#/#...#...#/####.####/....#....",
                    JournalSymbol.Experience   => "....#..../...###.../..##.##../.##...##./....#..../...###.../..##.##../.##...##./.........",
                    JournalSymbol.Gold         => "..#####../.##...##./##..#..##/#...#...#/#...#...#/#...#...#/##..#..##/.##...##./..#####..",
                    JournalSymbol.Attack       => "......###/.....####/....####./...####../..####.../..##...../.###...../####...../##.......",
                    JournalSymbol.Defence      => ".#######./.#.....#./.#..#..#./.#..#..#./.#####.#./..#...#../..#...#../...###.../....#....",
                    JournalSymbol.Health       => ".##...##./####.####/#########/#########/.#######./..#####../...###.../....#..../.........",
                    _                          => "........./....##.../...##..../..##...../.#######./.....##../....##.../...##..../........."
                };
                const int side = 9;
                var texture = new Texture2D(side, side, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color32[side * side];
                for (int row = 0; row < side; row++)
                for (int column = 0; column < side; column++)
                    pixels[(side - 1 - row) * side + column] = new Color32(255, 255, 255, rows[row * (side + 1) + column] == '#' ? (byte)255 : (byte)0);
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                sprite = Sprite.Create(texture, new Rect(0, 0, side, side), new Vector2(.5f, .5f));
                journalSymbols.Add(symbol, sprite);
            }
            var icon = Panel(parent, tint, (x, y, x, y));
            icon.name = "Journal icon " + symbol;
            icon.sizeDelta = Vector2.one * size;
            icon.anchoredPosition = new Vector2(offsetX, 0);
            icon.GetComponent<Image>().sprite = sprite;
            return icon;
        }

        /// <summary>获取日志文字使用的字体。</summary>
        private Font JournalFont()
        {
            if (journalFont == null)
            {
                var families = Font.GetOSInstalledFontNames();
                var supported = new[] { "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "Noto Sans SC", "SimHei" };
                var family = supported.FirstOrDefault(families.Contains);
                journalFont = family != null ? Font.CreateDynamicFontFromOSFont(family, 19) : font;
            }
            return journalFont;
        }

        /// <summary>配置日志卡片的面板背景。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="tint">叠加到图像或顶点的颜色。</param>
        /// <param name="bounds">用于定位或裁剪的边界。</param>
        private RectTransform RoundedJournalPanel(RectTransform parent, Color tint, (float left, float bottom, float right, float top) bounds)
        {
            var (left, bottom, right, top) = bounds;
            var rect = InstantiateUi("Widgets/RoundedPanel", parent);
            PlaceUi(rect, left, bottom, right, top);
            rect.GetComponent<Image>().color = tint;
            return rect;
        }

        /// <summary>释放日志展示持有的运行时资源。</summary>
        private void OnDestroy()
        {
            Unbind();
            backgroundDownload?.CancelDownload();
            if (journalSweepTexture != null) Destroy(journalSweepTexture);
            if (journalPulseTexture != null) Destroy(journalPulseTexture);
            if (journalAnnouncementTexture != null) Destroy(journalAnnouncementTexture);
            foreach (var sprite in journalSymbols.Values)
            {
                Destroy(sprite.texture);
                Destroy(sprite);
            }
        }

        /// <summary>建立属性奖励从日志飞向状态栏的演出数据。</summary>
        /// <param name="rows">待布局或播放的日志条目集合。</param>
        private List<JournalTransfer> BuildJournalTransfers(List<JournalEntrance> rows)
        {
            var transfers = new List<JournalTransfer>();
            if (!journalPreviousStats.HasValue || game.Phase != Phase.Trail) return transfers;
            var previous = journalPreviousStats.Value;
            var settled = ReadJournalStats();
            var targets = new HashSet<Text>();
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                var entry = rows[i];
                for (int j = 0; j < entry.details.Length; j++)
                {
                    var detail = entry.details[j];
                    Text target = detail.attribute switch
                    {
                        "Experience" when previous.level != settled.level || previous.experience != settled.experience => experienceCaption,
                        "HP" or "HPMax" when previous.hp != settled.hp || previous.maxHp != settled.maxHp => healthCaption,
                        "Attack" when previous.attack != settled.attack => attackCaption,
                        "Defence" or "Defense" when previous.defence != settled.defence => defenceCaption,
                        _ => null
                    };
                    if (target == null || !targets.Add(target)) continue;
                    transfers.Add(new JournalTransfer
                    {
                        source = (RectTransform)detail.group.transform,
                        target = target.rectTransform,
                        start = entry.startTime + entry.DetailStart + JournalDetailDelay(j) + .18f,
                        value = detail.value,
                        color = detail.negative ? JournalCoral : JournalGreen
                    });
                }
            }
            return transfers;
        }

        /// <summary>奖励从日志移动到属性栏的时长。</summary>
        private const float JournalTransferDuration = .32f;

        /// <summary>属性计数过渡的时长。</summary>
        private const float JournalCounterDuration = .26f;

        /// <summary>推进奖励飞行动画并更新目标处的显示。</summary>
        /// <param name="scroll">当前滚动控件或滚动状态。</param>
        /// <param name="transfers">当前等待播放的奖励飞行记录。</param>
        /// <param name="elapsed">当前阶段已经过的时间。</param>
        /// <param name="before">变化之前的值。</param>
        /// <param name="after">变化完成后的值。</param>
        private void AnimateJournalTransfers(ScrollRect scroll, List<JournalTransfer> transfers, float elapsed,
            JourneyStats before, JourneyStats after)
        {
            foreach (var transfer in transfers)
            {
                if (elapsed < transfer.start) continue;
                float arrival = elapsed - transfer.start - JournalTransferDuration;
                if (arrival >= 0)
                {
                    float blend = Mathf.SmoothStep(0, 1, Mathf.Clamp01(arrival / JournalCounterDuration));
                    if (transfer.target == attackCaption.rectTransform)
                        attackCaption.text = Mathf.RoundToInt(Mathf.Lerp(before.attack, after.attack, blend)).ToString();
                    else if (transfer.target == defenceCaption.rectTransform)
                        defenceCaption.text = Mathf.RoundToInt(Mathf.Lerp(before.defence, after.defence, blend)).ToString();
                    else if (transfer.target == healthCaption.rectTransform)
                    {
                        displayedMaxHp = Mathf.RoundToInt(Mathf.Lerp(before.maxHp, after.maxHp, blend));
                        UpdateJourneyHealth(Mathf.RoundToInt(Mathf.Lerp(before.hp, after.hp, blend)));
                    }
                    else if (before.level == after.level)
                    {
                        float xp = Mathf.Lerp(before.experience, after.experience, blend);
                        experienceFill.fillAmount = xp / Math.Max(1, after.nextExperience);
                    }
                }
                if (!transfer.started)
                {
                    transfer.started = true;
                    var center = transfer.source.TransformPoint(transfer.source.rect.center);
                    if (!scroll.viewport.rect.Contains(scroll.viewport.InverseTransformPoint(center))) continue;
                    if (journalTransferLayer == null)
                        journalTransferLayer = MountPart(overlay, "Journal/AnimateJournalTransfers/Journey reward transfers");
                    transfer.origin = journalTransferLayer.InverseTransformPoint(center);
                    transfer.visual = MountPanel(journalTransferLayer, "Journal/AnimateJournalTransfers/RoundedJournalPanel", color: transfer.color);
                    transfer.visual.name = "Journey reward transfer";
                    MountText(transfer.visual, "Journal/AnimateJournalTransfers/JournalCaption", value: transfer.value, selectedFont: JournalFont());
                }
                if (transfer.visual == null) continue;
                float progress = Mathf.Clamp01((elapsed - transfer.start) / JournalTransferDuration);
                var target = (Vector2)journalTransferLayer.InverseTransformPoint(transfer.target.TransformPoint(transfer.target.rect.center));
                var path = Vector2.Lerp(transfer.origin, target, Mathf.SmoothStep(0, 1, progress));
                path.x += 22 * Mathf.Sin(progress * Mathf.PI);
                transfer.visual.localPosition = path;
                transfer.visual.localScale = Vector3.one * Mathf.Lerp(1, .55f, progress);
                transfer.visual.gameObject.SetActive(progress < 1);
            }
        }

        /// <summary>计算详情在日志演出中的出现延时。</summary>
        /// <param name="index">目标条目在当前序列中的位置。</param>
        private static float JournalDetailDelay(int index) => Mathf.Min(.18f, index * .06f);

        /// <summary>运势滚动过程中使用的预览条目。</summary>
        private static readonly string[] FortuneReelPreviews =
        {
            "远处的风声渐渐平息。", "路边留下了一串脚印。", "枝叶间闪过一点微光。",
            "石阶上传来轻响。", "几片落叶掠过小路。", "树影里传来一阵窸窣声。",
            "薄雾散开，前方显出一条小路。", "一只鸟从路旁飞起。", "云影越过了山坡。",
            "溪水绕过一块灰白的石头。", "远处响起一声铃。", "一枚种子落在肩头。",
            "草丛里露出半截路标。", "坡下升起一缕炊烟。", "一阵细雨掠过林梢。",
            "落日照亮了桥面。", "树根旁冒出几朵蘑菇。", "湿土上留着车辙。", "一根芦苇随风摇动。"
        };

        /// <summary>生成用于展示运势结果的滚动内容。</summary>
        /// <param name="entry">当前处理的条目。</param>
        private void CreateFortuneReel(JournalEntrance entry)
        {
            var story = entry.rollingStory;
            var viewport = MountPart((RectTransform)story.transform.parent, "Journal/CreateFortuneReel/Fortune text reel");
            viewport.sizeDelta = new Vector2(0, story.fontSize + 9);
            entry.reel = viewport;
            entry.reelEntries = new Text[FortuneReelPreviews.Length + 1];
            for (int i = 0; i < entry.reelEntries.Length; i++)
            {
                string line = i == 0 ? story.text : FortuneReelPreviews[i - 1];
                var caption = MountText(viewport, "Journal/CreateFortuneReel/caption", value: line, size: story.fontSize, color: story.color, style: story.fontStyle, selectedFont: JournalFont());
                caption.verticalOverflow = VerticalWrapMode.Truncate;
                entry.reelEntries[i] = caption;
            }
            story.enabled = false;
            AnimateFortuneReel(entry, 0);
        }

        /// <summary>更新运势滚动过程并停在确定结果。</summary>
        /// <param name="entry">当前处理的条目。</param>
        /// <param name="time">当前动作的采样时间。</param>
        private static void AnimateFortuneReel(JournalEntrance entry, float time)
        {
            if (time >= FortuneReelRollTime)
            {
                entry.reel.gameObject.SetActive(false);
                entry.rollingStory.enabled = true;
                return;
            }
            float remaining = 1 - Mathf.Clamp01(time / FortuneReelRollTime);
            float step = entry.reel.rect.height + 3;
            float start = (entry.reelEntries.Length - 1) * remaining * remaining;
            for (int i = 0; i < entry.reelEntries.Length; i++)
                entry.reelEntries[i].rectTransform.anchoredPosition = Vector2.up * ((start - i) * step);
        }

        /// <summary>建立当前事件的日志提示层。</summary>
        /// <param name="entry">当前处理的条目。</param>
        private (CanvasGroup group, RectTransform label, RawImage glow, RectTransform[] glints) CreateJournalAnnouncement(JournalEntrance entry)
        {
            if (journalAnnouncementTexture == null)
                journalAnnouncementTexture = JournalEffectTexture(96, 96, (x, y) =>
                {
                    float falloff = Mathf.Clamp01(1 - new Vector2((x - .5f) * 2, (y - .5f) * 2).magnitude);
                    return falloff * falloff;
                });

            var center = MountPart(journalSealLayer, "Journal/CreateJournalAnnouncement/Journey result announcement");
            var group = center.GetComponent<CanvasGroup>();
            group.alpha = 0;
            group.blocksRaycasts = false;
            var glow = JournalEffectImage(center, "Journey result glow", journalAnnouncementTexture, false);
            var glints = new RectTransform[entry.Great ? 8 : 5];
            Color color = Color.Lerp(entry.SealLight, Color.white, .72f);
            for (int i = 0; i < glints.Length; i++)
                glints[i] = JourneySymbolAt(center, JournalSymbol.GreatFortune, color, .5f, .5f, 7 + 3 * (i % 3));
            string text = entry.Insight ? "领悟" : entry.Great ? "大吉" : "小吉";
            var label = MountText(center, "Journal/CreateJournalAnnouncement/label", value: text, size: entry.Great ? 42 : 35, color: color).rectTransform;
            return (group, label, glow, glints);
        }

        /// <summary>推进日志提示的出现与消退动画。</summary>
        /// <param name="entry">当前处理的条目。</param>
        /// <param name="time">当前动作的采样时间。</param>
        private static void AnimateJournalAnnouncement(JournalEntrance entry, float time)
        {
            var (group, label, glow, glints) = entry.announcement;
            bool great = entry.Great;
            float progress = Mathf.InverseLerp(.07f, great ? .88f : .61f, time);
            float entrance = Mathf.SmoothStep(0, 1, Mathf.Clamp01(progress / .25f));
            group.alpha = entrance * (1 - Mathf.InverseLerp(.62f, 1, progress));
            label.anchoredPosition = Vector2.up * Mathf.Lerp(-15, 7, entrance);
            label.localScale = Vector3.one * (Mathf.Lerp(.72f, 1, entrance) + .13f * Mathf.Sin(progress * Mathf.PI));
            glow.rectTransform.sizeDelta = new Vector2(great ? 435 : 340, great ? 186 : 150) * Mathf.Lerp(.63f, 1.24f, progress);
            glow.rectTransform.anchoredPosition = Vector2.down * 10;
            glow.color = entry.SealLight;
            for (int i = 0; i < glints.Length; i++)
            {
                float angle = (i + .35f) * 2 * Mathf.PI / glints.Length;
                float reach = Mathf.Lerp(.36f, 1, progress) * (great ? 136 : 112);
                var drift = entry.Insight ? Vector2.up * (26 * progress) : Vector2.zero;
                glints[i].anchoredPosition = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * .44f) * reach + drift;
                glints[i].localScale = Vector3.one * (.85f + .23f * Mathf.Sin(progress * 8 + i));
            }
        }

        /// <summary>创建运势印章的演出元素。</summary>
        /// <param name="entry">当前处理的条目。</param>
        private JournalSealEffect CreateJournalSealEffect(JournalEntrance entry)
        {
            if (journalSweepTexture == null)
            {
                journalSweepTexture = JournalEffectTexture(144, 32, (x, y) =>
                {
                    float distance = Mathf.Abs(x - (.5f + (y - .5f) * .32f));
                    float core = Mathf.Clamp01(1 - distance / .034f);
                    float feather = Mathf.Clamp01(1 - distance / .16f);
                    return Mathf.Max(core * .92f, feather * feather * .64f);
                });
                journalPulseTexture = JournalEffectTexture(64, 64, (x, y) =>
                {
                    float radius = new Vector2(x - .5f, y - .5f).magnitude;
                    return Mathf.Clamp01(1 - Mathf.Abs(radius - .38f) / .065f);
                });
            }
            var sweep = JournalEffectImage(entry.body, "Journal light sweep", journalSweepTexture, true);
            var echo = entry.Great ? JournalEffectImage(entry.body, "Journal light sweep echo", journalSweepTexture, true) : null;
            var layer = MountPart(entry.body, "Journal/CreateJournalSealEffect/Journal seal effects");
            var pulse = JournalEffectImage(layer, "Journal seal pulse", journalPulseTexture, false);
            if (journalSealLayer == null)
                journalSealLayer = MountPart(overlay, "Journal/CreateJournalSealEffect/Journey result effects");
            var token = MountPanel(journalSealLayer, "Journal/CreateJournalSealEffect/token", color: JournalAccent(entry.kind));
            token.name = "Journal flying seal";
            token.sizeDelta = Vector2.one * (entry.Great ? 40 : 32);
            JourneySymbolAt(token, entry.SealSymbol, Color.white, .5f, .5f, entry.Great ? 24 : 19);
            var opacity = token.GetComponent<CanvasGroup>();
            opacity.alpha = 0;
            opacity.blocksRaycasts = false;
            return new JournalSealEffect { sweep = sweep, echo = echo, layer = layer, pulse = pulse, token = token, tokenOpacity = opacity };
        }

        /// <summary>获取日志特效使用的纹理。</summary>
        /// <param name="width">目标区域的宽度。</param>
        /// <param name="height">目标区域的高度。</param>
        /// <param name="coverage">目标图形覆盖的范围。</param>
        private static Texture2D JournalEffectTexture(int width, int height, Func<float, float, float> coverage)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels[y * width + x] = new Color32(255, 255, 255, (byte)(coverage(x / (width - 1f), y / (height - 1f)) * 255));
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        /// <summary>将特效纹理绑定到界面图片。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="name">需要查找或展示的名称。</param>
        /// <param name="texture">需要绘制或采样的纹理。</param>
        /// <param name="fill">需要更新填充量的图形。</param>
        private RawImage JournalEffectImage(RectTransform parent, string name, Texture2D texture, bool fill)
        {
            var rect = InstantiateUi(fill ? "Widgets/JournalSweep" : "Widgets/JournalEffect", parent);
            rect.name = name;
            if (fill) rect.SetAsFirstSibling();
            var image = rect.GetComponent<RawImage>();
            image.texture = texture;
            image.color = Color.clear;
            return image;
        }

        /// <summary>更新印章扫光的位置和透明度。</summary>
        /// <param name="image">要更新的图像控件。</param>
        /// <param name="color">显示时采用的颜色。</param>
        /// <param name="time">当前动作的采样时间。</param>
        /// <param name="start">本次操作的起点。</param>
        /// <param name="end">当前阶段的终点。</param>
        /// <param name="intensity">效果强度。</param>
        private static void AnimateJournalSweep(RawImage image, Color color, float time, float start, float end, float intensity)
        {
            float progress = Mathf.InverseLerp(start, end, time);
            image.uvRect = new Rect(Mathf.Lerp(.91f, -.87f, progress), 0, 1, 1);
            color.a = intensity * Mathf.Clamp01(Mathf.Sin(progress * Mathf.PI));
            image.color = color;
        }

        /// <summary>推进印章入场及其附属特效。</summary>
        /// <param name="entry">当前处理的条目。</param>
        /// <param name="time">当前动作的采样时间。</param>
        private void AnimateJournalSeal(JournalEntrance entry, float time)
        {
            var effect = entry.effect;
            var tint = entry.SealLight;
            AnimateJournalSweep(effect.sweep, tint, time, .18f, entry.Great ? .80f : .60f, entry.Great ? .94f : .86f);
            if (effect.echo != null)
                AnimateJournalSweep(effect.echo, Tint(0xFF9295), time, entry.BadgeArrival - .36f, entry.BadgeArrival + .16f, .80f);

            var badge = (RectTransform)entry.badge.transform;
            Vector3 target = badge.TransformPoint(badge.rect.center);
            Vector2 finish = journalSealLayer.InverseTransformPoint(target);
            float launch = entry.BadgeArrival - .25f;
            float flight = Mathf.InverseLerp(launch, entry.BadgeArrival, time);
            var start = new Vector2(0, journalSealLayer.rect.height * -.31f);
            Vector2 position = Vector2.Lerp(start, finish, Mathf.SmoothStep(0, 1, flight));
            position.x += Mathf.Sin(flight * Mathf.PI) * 21;
            if (flight > 0 && flight < 1 && journalSealLayer.GetSiblingIndex() != journalSealLayer.parent.childCount - 1)
                journalSealLayer.SetAsLastSibling();
            effect.token.localPosition = position;
            effect.token.localRotation = Quaternion.Euler(0, 0, (1 - flight) * -25);
            bool visible = journalScroll.viewport.rect.Contains(journalScroll.viewport.InverseTransformPoint(target));
            effect.tokenOpacity.alpha = visible ? Mathf.InverseLerp(0, .24f, flight) * (1 - Mathf.InverseLerp(.86f, 1, flight)) : 0;

            float pulse = Mathf.InverseLerp(entry.BadgeArrival, entry.BadgeArrival + .30f, time);
            effect.pulse.rectTransform.localPosition = effect.layer.InverseTransformPoint(target);
            effect.pulse.rectTransform.sizeDelta = Vector2.one * Mathf.Lerp(24, entry.Great ? 90 : 66, pulse);
            tint.a = Mathf.Clamp01(Mathf.Sin(pulse * Mathf.PI));
            effect.pulse.color = tint;
        }

        /// <summary>计算新增条目出现时的滚动起点、终点与时长。</summary>
        /// <param name="scroll">当前滚动控件或滚动状态。</param>
        /// <param name="rows">待布局或播放的日志条目集合。</param>
        /// <param name="offset">相对于基准位置的偏移。</param>
        /// <param name="extent">可用的最大范围。</param>
        private static float PlanJournalScroll(ScrollRect scroll, List<JournalEntrance> rows, float offset, float extent)
        {
            float height = Mathf.Max(1, scroll.viewport.rect.height);
            float next = 0, end = .54f;
            for (int i = 0; i < rows.Count; i++)
            {
                var entry = rows[i];
                float bottom = -(entry.row.localPosition.y + entry.row.rect.yMin);
                float target = i == rows.Count - 1 ? extent : Mathf.Clamp(bottom + JournalBottomTolerance - height, offset, extent);
                float distance = target - offset;
                entry.startTime = next;
                entry.scrollFrom = offset;
                entry.scrollTo = target;
                entry.scrollDuration = distance > 0 ? .20f : 0;
                offset = target;

                float effectEnd = entry.HasSeal ? entry.BadgeArrival + .30f : .36f;
                float detailEnd = entry.details.Length == 0 ? 0 : entry.DetailStart + JournalDetailDelay(entry.details.Length - 1) + .18f;
                float revealTime = Mathf.Max(entry.scrollDuration, Mathf.Max(effectEnd, detailEnd));
                end = Mathf.Max(end, next + revealTime);
                next += entry.HasSeal ? revealTime : Mathf.Max(.10f, entry.scrollDuration);
            }
            return end;
        }

        /// <summary>驱动日志演出及滚动的逐帧更新。</summary>
        /// <param name="scroll">当前滚动控件或滚动状态。</param>
        /// <param name="rows">待布局或播放的日志条目集合。</param>
        /// <param name="start">本次操作的起点。</param>
        /// <param name="extent">可用的最大范围。</param>
        private IEnumerator AnimateJournal(ScrollRect scroll, List<JournalEntrance> rows, float start, float extent)
        {
            float duration = PlanJournalScroll(scroll, rows, start, extent);
            var transfers = BuildJournalTransfers(rows);
            var before = journalPreviousStats.GetValueOrDefault();
            var after = transfers.Count > 0 ? ReadJournalStats() : default;
            if (journalAction != null) journalAction.interactable = false;
            foreach (var entry in rows)
            {
                entry.group = entry.body.parent.GetComponent<CanvasGroup>();
                entry.group.alpha = 0;
                if (entry.badge != null) entry.badge.alpha = 0;
                foreach (var detail in entry.details) detail.group.alpha = 0;
                if (entry.rollingStory != null) CreateFortuneReel(entry);
                if (entry.HasSeal)
                {
                    entry.effect = CreateJournalSealEffect(entry);
                    if (game.Phase == Phase.Trail || game.Phase == Phase.Event)
                        entry.announcement = CreateJournalAnnouncement(entry);
                }
                else if (entry.kind == JournalCardKind.Setback)
                {
                    var warning = MountPart(entry.body, "Journal/AnimateJournal/warning");
                    warning.name = "Journal setback flash";
                    warning.SetAsFirstSibling();
                    entry.warningLine = warning.GetComponent<Image>();
                }
            }

            foreach (var transfer in transfers)
                duration = Mathf.Max(duration, transfer.start + JournalTransferDuration + JournalCounterDuration);
            int activeRow = 0;
            for (float elapsed = 0; elapsed < duration && scroll != null && !journalScrollTouched; elapsed += Mathf.Min(Time.unscaledDeltaTime, .07f))
            {
                while (activeRow + 1 < rows.Count && elapsed >= rows[activeRow + 1].startTime) activeRow++;
                var active = rows[activeRow];
                float progress = Mathf.InverseLerp(active.startTime, active.startTime + active.scrollDuration, elapsed);
                float offset = Mathf.Lerp(active.scrollFrom, active.scrollTo, progress);
                SetJournalOffset(scroll, offset, extent);
                for (int i = 0; i <= activeRow; i++) AnimateJournalEntry(rows[i], elapsed - rows[i].startTime);
                AnimateJournalTransfers(scroll, transfers, elapsed, before, after);
                yield return null;
            }

            if (scroll != null && !journalScrollTouched) SetJournalOffset(scroll, extent, extent);
            foreach (var entry in rows)
            {
                if (entry.body == null) continue;
                ((RectTransform)entry.group.transform).anchoredPosition = Vector2.zero;
                entry.group.transform.localScale = Vector3.one;
                entry.group.alpha = 1;
                if (entry.reel != null)
                {
                    entry.rollingStory.enabled = true;
                    Destroy(entry.reel.gameObject);
                }
                if (entry.badge != null)
                {
                    entry.badge.alpha = 1;
                    entry.badge.transform.localScale = Vector3.one;
                }
                foreach (var detail in entry.details)
                {
                    detail.group.alpha = 1;
                    detail.group.transform.localScale = Vector3.one;
                }
                if (entry.warningLine != null) Destroy(entry.warningLine.gameObject);
                if (entry.effect != null)
                {
                    Destroy(entry.effect.sweep.gameObject);
                    if (entry.effect.echo != null) Destroy(entry.effect.echo.gameObject);
                    Destroy(entry.effect.layer.gameObject);
                }
            }
            journalEntrance = null;
            FinishJournalPresentation();
        }

        /// <summary>更新单条日志卡片的入场表现。</summary>
        /// <param name="entry">当前处理的条目。</param>
        /// <param name="time">当前动作的采样时间。</param>
        private void AnimateJournalEntry(JournalEntrance entry, float time)
        {
            float appear = Mathf.SmoothStep(0, 1, Mathf.Clamp01(time / .23f));
            entry.group.alpha = appear;
            var card = (RectTransform)entry.group.transform;
            float nudge = entry.kind == JournalCardKind.Setback && time < .24f
                ? Mathf.Sin(time * 55) * (1 - time / .24f) * 9 : 0;
            card.anchoredPosition = new Vector2(nudge, -12 * (1 - appear));
            bool emphasize = entry.kind == JournalCardKind.Victory || entry.Insight;
            if (emphasize) card.localScale = Vector3.one * Mathf.Lerp(.96f, 1, appear);
            if (entry.reel != null)
            {
                if (entry.reel.gameObject.activeSelf) AnimateFortuneReel(entry, time);
                float scale = Mathf.SmoothStep(1, 1.05f, Mathf.InverseLerp(.10f, 1.40f, time));
                if (time >= FortuneReelRollTime)
                    scale = time < 1.60f ? Mathf.SmoothStep(1.05f, .70f, Mathf.InverseLerp(1.50f, 1.60f, time))
                        : Mathf.SmoothStep(.70f, 1, Mathf.InverseLerp(1.60f, 1.70f, time));
                card.localScale = Vector3.one * scale;
            }
            if (entry.badge != null)
            {
                float badgeStart = entry.HasSeal ? entry.BadgeArrival : entry.DetailStart;
                float progress = Mathf.InverseLerp(badgeStart, badgeStart + .15f, time);
                entry.badge.alpha = progress;
                entry.badge.transform.localScale = Vector3.one * (Mathf.Lerp(.84f, 1, progress) + .14f * Mathf.Sin(progress * Mathf.PI));
            }
            for (int i = 0; i < entry.details.Length; i++)
            {
                var detail = entry.details[i].group;
                detail.alpha = Mathf.SmoothStep(0, 1, Mathf.Clamp01((time - entry.DetailStart - JournalDetailDelay(i)) / .18f));
                if (entry.Insight)
                    detail.transform.localScale = Vector3.one * (Mathf.Lerp(.76f, 1, detail.alpha) + .13f * Mathf.Sin(detail.alpha * Mathf.PI));
                else if (emphasize) detail.transform.localScale = Vector3.one * Mathf.Lerp(.84f, 1, detail.alpha);
            }
            if (entry.effect != null) AnimateJournalSeal(entry, time);
            if (entry.announcement.group != null) AnimateJournalAnnouncement(entry, time);
            if (entry.warningLine != null)
            {
                float burst = Mathf.InverseLerp(.04f, .34f, time);
                entry.warningLine.rectTransform.anchorMax = new Vector2(Mathf.Lerp(.996f, .008f, burst), .05f);
                entry.warningLine.color = new Color(JournalCoral.r, JournalCoral.g, JournalCoral.b, .88f * Mathf.Sin(burst * Mathf.PI));
            }
        }
    }
}
