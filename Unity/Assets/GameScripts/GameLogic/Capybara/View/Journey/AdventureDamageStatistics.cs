using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace CapybaraRebuild
{
    public sealed partial class AdventureScreen
    {
        /// <summary>统计面板的底色。</summary>
        private static readonly Color StatisticsPaper=Tint(0xFAF1DD);
        /// <summary>统计面板的次要文字色。</summary>
        private static readonly Color StatisticsMuted=Tint(0xA4BDBB);
        /// <summary>伤害指标的强调色。</summary>
        private static readonly Color StatisticsDamage=Tint(0xFFB65F);
        /// <summary>恢复指标的强调色。</summary>
        private static readonly Color StatisticsRecovery=Tint(0x7DE0BC);
        /// <summary>界面当前展示的统计快照。</summary>
        private List<BattleStatistic> displayedBattleStatistics;
        /// <summary>当前伤害统计弹窗。</summary>
        private RectTransform damageStatisticsPopup;
        /// <summary>识别当前统计演出的运行标记。</summary>
        private Run damageStatisticsRun;

        /// <summary>挂载伤害统计入口。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="result">已结算的操作结果。</param>
        private void AddDamageStatisticsEntry(RectTransform parent,bool result)
        {
            var button=InstantiateUi(result?"Widgets/DamageResultEntry":"Widgets/DamageJourneyEntry",parent);
            button.GetComponent<Button>().onClick.AddListener(DrawDamageStatistics);
        }

        /// <summary>创建当前战斗的统计面板。</summary>
        private void DrawDamageStatistics()
        {
            if(damageStatisticsPopup!=null || game.Run==null) return;
            var shade=LoadView("DamageStatistics",portrait);
            damageStatisticsPopup=shade;
            damageStatisticsRun=game.Run;
            var backdrop=UiChild(shade,"Backdrop");
            BindButton(backdrop.GetComponent<Image>(),CloseDamageStatistics);

            var content=UiChild(shade,"Content");
            content.GetComponent<Image>().raycastTarget=true;
            MountText(content, "DamageStatistics/DrawDamageStatistics/战斗统计", selectedFont: JournalFont());
            var close=MountPart(content, "DamageStatistics/DrawDamageStatistics/close");
            close.name="Close battle statistics";
            MountText(close, "DamageStatistics/DrawDamageStatistics/×", selectedFont: JournalFont());
            BindButton(close.GetComponent<Image>(),CloseDamageStatistics);

            var tabs=MountPart(content, "DamageStatistics/DrawDamageStatistics/tabs");
            var damageTab=MountPart(tabs, "DamageStatistics/DrawDamageStatistics/damageTab");
            var recoveryTab=MountPart(tabs, "DamageStatistics/DrawDamageStatistics/recoveryTab");
            damageTab.name="Damage tab";
            recoveryTab.name="Recovery tab";
            var damageLabel=MountText(damageTab, "DamageStatistics/DrawDamageStatistics/伤害", selectedFont: JournalFont());
            var recoveryLabel=MountText(recoveryTab, "DamageStatistics/DrawDamageStatistics/治疗", selectedFont: JournalFont());

            var summary=MountPart(content, "DamageStatistics/DrawDamageStatistics/summary");
            var summaryLabel=MountText(summary, "DamageStatistics/DrawDamageStatistics/总伤害", selectedFont: JournalFont());
            var total=MountText(summary, "DamageStatistics/DrawDamageStatistics/JournalCaption", selectedFont: JournalFont());
            MountText(content, "DamageStatistics/DrawDamageStatistics/技能", selectedFont: JournalFont());
            MountText(content, "DamageStatistics/DrawDamageStatistics/数值", selectedFont: JournalFont());
            MountText(content, "DamageStatistics/DrawDamageStatistics/100% 为该页最高值", selectedFont: JournalFont());

            var scroll=MountPart(content, "DamageStatistics/DrawDamageStatistics/scroll").GetComponent<ScrollRect>();
            scroll.name="Battle statistics rows";
            scroll.content.GetComponent<VerticalLayoutGroup>().spacing=5;
            bool recovery=false;
            BattleStatistic[] last=null;

            // 刷新所选分类的统计行。
            // resetScroll 为是否将列表阅读位置复位。
            void UpdateRows(bool resetScroll)
            {
                var stats=displayedBattleStatistics??damageStatisticsRun.battleStatistics;
                var rows=stats.Where(row=>row.value>0 && row.IsRecovery==recovery).OrderByDescending(row=>row.value).ToArray();
                if(!resetScroll && last!=null && last.SequenceEqual(rows)) return;
                last=rows;
                total.text=FormatStatistic(rows.Sum(row=>(decimal)row.value));
                float position=resetScroll?1:scroll.verticalNormalizedPosition;
                scroll.StopMovement();
                foreach(Transform row in scroll.content) CloseSkillLayer((RectTransform)row);
                if(rows.Length==0)
                {
                    var empty=MountPart(scroll.content, "DamageStatistics/DrawDamageStatistics/Empty");
                    empty.GetComponent<LayoutElement>().preferredHeight=scroll.viewport.rect.height;
                    MountText(empty, "DamageStatistics/DrawDamageStatistics/JournalCaption 2", value: recovery?"暂无治疗记录":"暂无伤害记录", selectedFont: JournalFont());
                }
                else foreach(var row in rows) DrawDamageStatisticRow(scroll.content,row,rows[0].value);
                LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
                scroll.verticalNormalizedPosition=position;
            }

            // 切换伤害或恢复统计。
            // showRecovery 为是否切换到恢复量统计。
            void SelectTab(bool showRecovery)
            {
                recovery=showRecovery;
                damageTab.GetComponent<Image>().color=recovery?Color.clear:StatisticsDamage;
                recoveryTab.GetComponent<Image>().color=recovery?StatisticsRecovery:Color.clear;
                damageLabel.color=recovery?StatisticsMuted:Ink;
                recoveryLabel.color=recovery?Ink:StatisticsMuted;
                summaryLabel.text=recovery?"总治疗":"总伤害";
                total.color=recovery?StatisticsRecovery:StatisticsDamage;
                UpdateRows(true);
            }

            BindButton(damageTab.GetComponent<Image>(),()=>SelectTab(false));
            BindButton(recoveryTab.GetComponent<Image>(),()=>SelectTab(true));
            SelectTab(false);
            StartCoroutine(AnimateDamageStatistics(content));
            StartCoroutine(RefreshDamageStatistics(shade,()=>UpdateRows(false)));
        }

        /// <summary>关闭统计弹窗。</summary>
        private void CloseDamageStatistics()
        {
            if(damageStatisticsPopup!=null) CloseSkillLayer(damageStatisticsPopup);
            damageStatisticsPopup=null;
            damageStatisticsRun=null;
        }

        /// <summary>更新统计层的可见性和显示状态。</summary>
        private void UpdateDamageStatisticsLayer()
        {
            if(damageStatisticsPopup==null) return;
            if(game?.Run!=damageStatisticsRun || game.Phase==Phase.Skill) CloseDamageStatistics();
            else damageStatisticsPopup.SetAsLastSibling();
        }

        /// <summary>播放统计面板的展示动画。</summary>
        /// <param name="content">当前界面承载的内容。</param>
        private static IEnumerator AnimateDamageStatistics(RectTransform content)
        {
            var group=content.GetComponent<CanvasGroup>();
            const float duration=.20f;
            for(float elapsed=0; elapsed<duration && content!=null; elapsed+=Time.unscaledDeltaTime)
            {
                float progress=Mathf.SmoothStep(0,1,elapsed/duration);
                group.alpha=progress;
                content.anchoredPosition=Vector2.down*(1-progress)*16;
                yield return null;
            }
            if(content==null) yield break;
            group.alpha=1;
            content.anchoredPosition=Vector2.zero;
        }

        /// <summary>按最新回合数据更新统计结果。</summary>
        /// <param name="popup">当前打开的弹窗。</param>
        /// <param name="refresh">是否刷新或需要触发的刷新操作。</param>
        private IEnumerator RefreshDamageStatistics(RectTransform popup,System.Action refresh)
        {
            while(popup!=null && popup.gameObject.activeInHierarchy)
            {
                yield return new WaitForSecondsRealtime(.5f);
                if(popup!=null && popup.gameObject.activeInHierarchy && game?.Run==damageStatisticsRun) refresh();
            }
        }

        /// <summary>显示单项累计值及相对占比。</summary>
        /// <param name="list">承载或保存条目的列表。</param>
        /// <param name="statistic">当前显示的一条战斗统计。</param>
        /// <param name="maximum">用于归一化或限制结果的最大值。</param>
        private void DrawDamageStatisticRow(RectTransform list,BattleStatistic statistic,long maximum)
        {
            var row=MountPart(list, "DamageStatistics/DrawDamageStatisticRow/row");
            row.name="Statistic";
            var label=MountText(row, "DamageStatistics/DrawDamageStatisticRow/label", value: StatisticsName(statistic), selectedFont: JournalFont());
            label.resizeTextForBestFit=true;
            label.resizeTextMinSize=13;
            MountText(row, "DamageStatistics/DrawDamageStatisticRow/JournalCaption", value: FormatStatistic(statistic.value), selectedFont: JournalFont());
            var track=MountPart(row, "DamageStatistics/DrawDamageStatisticRow/track");
            float fraction=(float)((decimal)statistic.value/maximum);
            Color accent=statistic.IsRecovery?StatisticsRecovery:StatisticsDamage;
            RoundedJournalPanel(track,accent,(0,0,fraction,1));
            MountText(row, "DamageStatistics/DrawDamageStatisticRow/JournalCaption 2", value: statistic.RelativePercent(maximum)+"%", color: accent, selectedFont: JournalFont());
        }

        /// <summary>获取统计条目的显示名称。</summary>
        /// <param name="row">单项累计统计记录。</param>
        private string StatisticsName(BattleStatistic row) => game.BattleSkillName(row.skillId) ?? row.kind switch
        {
            CombatActionKind.Attack=>"普通攻击",CombatActionKind.Counter=>"反击",
            CombatActionKind.PetStrike=>"宠物",CombatActionKind.ArtifactStrike=>"神器",
            CombatActionKind.Poison=>"中毒",CombatActionKind.Burn=>"灼烧",CombatActionKind.Bleed=>"流血",
            CombatActionKind.Heal=>"恢复",CombatActionKind.SkillStrike when row.effect==CombatEffect.Lightning=>"雷电",
            _=>"技能"
        };

        /// <summary>格式化统计数值。</summary>
        /// <param name="value">当前操作需要读取或应用的值。</param>
        private static string FormatStatistic(decimal value)
        {
            if(value<1000) return value.ToString("0",CultureInfo.InvariantCulture);
            if(value<1000000) return (value/1000m).ToString("0.#",CultureInfo.InvariantCulture)+"k";
            if(value<1000000000) return (value/1000000m).ToString("0.#",CultureInfo.InvariantCulture)+"m";
            return (value/1000000000m).ToString("0.#",CultureInfo.InvariantCulture)+"b";
        }

    }
}
