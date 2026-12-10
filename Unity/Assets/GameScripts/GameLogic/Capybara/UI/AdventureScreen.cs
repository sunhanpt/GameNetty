using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static CapybaraRebuild.GameAssets;

namespace CapybaraRebuild
{
    /// <summary>冒险场景的界面入口，根据会话状态切换营地、旅途及战斗界面，协调命令提交和战报播放。</summary>
    public sealed partial class AdventureScreen : MonoBehaviour
    {
        /// <summary>本场景的 UI 宿主，随冒险场景释放。</summary>
        private UiHost ui;
        /// <summary>页面与独立视图共用的 Prefab 控件绑定工具，生命周期跟随场景。</summary>
        private UiPrefabWidgets widgets;
        /// <summary>界面当前已完成资源准备的冒险读取模型。</summary>
        private Adventure game => displayed?.Game;
        /// <summary>承载冒险界面的画布。</summary>
        [SerializeField] private Canvas canvas=null;
        /// <summary>控制画布缩放的组件。</summary>
        [SerializeField] private CanvasScaler scaler=null;
        /// <summary>竖屏内容容器。</summary>
        [SerializeField] private RectTransform portrait=null;
        /// <summary>播放旅程音效的音源。</summary>
        [SerializeField] private AudioSource audioSource=null;
        /// <summary>承载弹窗与覆盖层的节点。</summary>
        private RectTransform overlay;
        /// <summary>逻辑输出画面的宽度与高度。</summary>
        public const int OutputWidth=1080, OutputHeight=1920;
        /// <summary>界面布局采用的参考宽高。</summary>
        public const int ReferenceWidth=604, ReferenceHeight=1080;
        /// <summary>竖屏布局的目标宽高比。</summary>
        private const float PortraitAspect=(float)OutputWidth/OutputHeight;
        /// <summary>上次布局的屏幕尺寸与当前战斗播放速度。</summary>
        private int lastWidth, lastHeight, speed=1;
        /// <summary>上次布局使用的画布缩放。</summary>
        private float lastCanvasScale;
        /// <summary>上次布局采用的屏幕安全区域。</summary>
        private Rect lastSafeArea;
        /// <summary>动态界面沿用的字体。</summary>
        private Font font;
        /// <summary>旅途及营地的世界表现控制器。</summary>
        private WorldView world;
        /// <summary>正在运行的营地美术预热协程。</summary>
        private Coroutine campWarmup;
        /// <summary>旅途资源是否已经预热。</summary>
        private bool journeyWarmed;
        /// <summary>是否已经发起战斗资源预热。</summary>
        private bool battleWarmupStarted;
        /// <summary>安排清理营地多余场景资源的帧标记。</summary>
        private int campTrimFrame = -1;
        /// <summary>上次营地展示的地图。</summary>
        private int? lastCampMap;
        /// <summary>当前资源准备进度提示。</summary>
        private Text assetStatus;
        /// <summary>界面操作占用、战斗暂停及回放进行中的标记。</summary>
        private bool busy, paused, playingBattle;
        /// <summary>显示回合、倍速、伤害、生命数值与百分比的文字控件。</summary>
        private Text roundCaption, speedCaption, damageCaption, healthCaption, healthPercent;
        /// <summary>显示经验、攻击和防御的文字控件。</summary>
        private Text experienceCaption, attackCaption, defenceCaption;
        /// <summary>战斗进度提示的点状控件。</summary>
        private Text battleDots;
        /// <summary>战斗提示动画的计时。</summary>
        private float battleDotsTime;
        /// <summary>战斗信息栏节点。</summary>
        private RectTransform battleHeader;
        /// <summary>生命条填充图像。</summary>
        private Image healthFill;
        /// <summary>经验条填充图像。</summary>
        private Image experienceFill;
        /// <summary>血条上限、当前显示值及本次过渡的起止生命值。</summary>
        private int displayedMaxHp, displayedHp, previousHp, targetHp;
        /// <summary>血条数值过渡的已用时长。</summary>
        private float healthChangeElapsed;
        /// <summary>一次生命值变化动画的时长。</summary>
        private const float HealthChangeDuration=.45f;
        /// <summary>战斗播放等待的时间步长。</summary>
        private float BattleTimeStep => paused?0:Time.unscaledDeltaTime*speed;
        /// <summary>当前选中的挑战页签。</summary>
        private int challengeTab=1;
        /// <summary>旅途日志的滚动容器。</summary>
        private ScrollRect journalScroll;
        /// <summary>待展示的操作失败信息。</summary>
        private string error;

        /// <summary>正文使用的深色。</summary>
        private static readonly Color Ink=Tint(0x273736);
        /// <summary>浅色内容背景。</summary>
        private static readonly Color Paper=Tint(0xFFF3D9);
        /// <summary>强调数值或标题的金色。</summary>
        private static readonly Color Gold=Tint(0xF8CA75);
        /// <summary>浅色文字和图像的基色。</summary>
        private static readonly Color White=Tint(0xFFF8E8);

        /// <summary>绑定场景和预制体中的界面控件，建立首次绘制所需状态。</summary>
        private void InitializeView()
        {
            if(world!=null) return;
            font=GameAssets.Load<Font>("Reference/Magic");
            if(font==null)
            {
                var family=new[]{"Microsoft YaHei","Microsoft JhengHei","PingFang SC","Noto Sans CJK SC","SimHei"}
                    .FirstOrDefault(Font.GetOSInstalledFontNames().Contains);
                font=family!=null?Font.CreateDynamicFontFromOSFont(family,28):Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            if(canvas==null || scaler==null || portrait==null || audioSource==null)
            {
                Debug.LogError("Adventure 场景缺少 Canvas、CanvasScaler、Portrait 或 AudioSource 的引用。",this);
                enabled=false;
                return;
            }
            Screen.orientation=ScreenOrientation.Portrait;
            LayoutPortrait();
            var hostPrefab = UiTemplate("Views/UiHost").GetComponent<UiHost>();
            if (hostPrefab == null) throw new InvalidOperationException("UiHost 预制体缺少 UiHost 组件。");
            widgets = new UiPrefabWidgets(portrait, SetUiSprite);
            world=new WorldView(Instantiate(ViewPrefab(AdventureViewId.World), portrait, false), font);
            ui=Instantiate(hostPrefab,portrait,false);
        }

        /// <summary>初始化冒险界面并显示当前存档所在页面。</summary>
        private async void Start()
        {
            if (game != null) return;
            try
            {
                await PrepareUiAsync(UiGroup.Camp);
                if (this == null || game != null) return;
                InitializeView();
                if (world == null) return;
                error = "请从 GameNetty 登录后进入旅程。";
                Refresh();
            }
            catch (Exception exception)
            {
                if (this != null) Debug.LogException(exception, this);
            }
        }

        /// <summary>每帧推进场景表现、界面动画和待处理的交互。</summary>
        private void Update()
        {
            if(world==null) return;
            openGate.CheckSource();
            if (!ui.IsManaged && CanNavigateBack() && Input.GetKeyDown(KeyCode.Escape)) ui.RequestBack();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            UpdateGmMenu();
#endif
            if (campTrimFrame >= 0 && Time.frameCount > campTrimFrame && game?.Phase == Phase.Camp &&
                !busy && !playingBattle && campWarmup == null && !WorldLoadsPending
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                && !IsGmPreview
#endif
                )
            {
                campTrimFrame = -1;
                world.TrimForCamp(game);
                battleWarmupStarted = false;
            }
            if(lastWidth!=Screen.width || lastHeight!=Screen.height || lastSafeArea!=Screen.safeArea ||
                !Mathf.Approximately(lastCanvasScale,canvas.scaleFactor)) LayoutPortrait();
            var phase=playingBattle?Phase.Battle:game?.Phase??Phase.Camp;
            bool inBattle=phase==Phase.Battle;
            world?.Animate(inBattle?BattleTimeStep:Time.unscaledDeltaTime,phase,paused,game?.IsBattlePrompt==true);
            if(healthCaption!=null && healthChangeElapsed<HealthChangeDuration)
            {
                healthChangeElapsed=Mathf.Min(HealthChangeDuration,healthChangeElapsed+BattleTimeStep);
                int health=Mathf.RoundToInt(Mathf.Lerp(previousHp,targetHp,healthChangeElapsed/HealthChangeDuration));
                if(health!=displayedHp) UpdateJourneyHealth(health);
            }
            if(battleDots!=null)
            {
                battleDotsTime+=inBattle?BattleTimeStep:Time.unscaledDeltaTime;
                int count=1+(int)(battleDotsTime*5)%3;
                string dots=count==1?"▪":count==2?"▪ ▪":"▪ ▪ ▪";
                if(battleDots.text!=dots) battleDots.text=dots;
            }
            if(heroPreview!=null) heroPreview.SetPose("idle",Time.unscaledTime,true);
            if(!busy && !paused && !syncRequired && game?.Phase==Phase.Battle
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                && gmMenu==null
#endif
            ) StartCoroutine(PlayRound());
        }

        /// <summary>按最新玩法阶段重新绘制当前页面。</summary>
        /// <param name="preserveScroll">刷新后是否保留原有阅读位置。</param>
        private void Refresh(bool preserveScroll=false)
        {
            ui.CaptureScroll(preserveScroll);
            SaveJournalScroll();
            journalScroll=null;
            journalAction=null;
            journalTravelFill=null;
            heroPreview=null;
            campMenu=null;
            playerHud=null;
            chapterWindow = chapterDetailWindow = null;
            sweepConfirm = campStart = null;
            refreshChapterBalance = null;
            roundCaption=speedCaption=damageCaption=healthCaption=healthPercent=null;
            experienceCaption=attackCaption=defenceCaption=null;
            battleDots=null;
            battleDotsTime=0;
            battleHeader=null;
            healthFill=experienceFill=null;
            var destination = game == null || game.Phase == Phase.Camp ? AdventureViewId.Camp : AdventureViewId.Journey;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (destination == AdventureViewId.Journey && lastCampMap.HasValue)
                StartCoroutine(SampleAfterCampExit());
#endif
            overlay = ui.ReplacePage(ViewPrefab(destination), preserveNavigation: game?.Phase == Phase.Camp);
            UpdateDamageStatisticsLayer();
            if(game==null)
            {
                var view=ui.MountContent(UiTemplate("Widgets/LoadError"), overlay);
                var caption=UiChild(view,"Message").GetComponent<Text>();
                if(error!=null) caption.text=error;
                UiChild(view,"Back to login").GetComponent<Button>().onClick.AddListener(LeaveAdventure);
                return;
            }
            if(game.Phase==Phase.Camp)
            {
                int mapId = game.Map?.id ?? 0;
                if (lastCampMap != mapId)
                    campTrimFrame = Time.frameCount;
                lastCampMap = mapId;
                DrawCamp();
            }
            else
            {
                lastCampMap = null;
                DrawJourney();
            }
            RefreshJourneyCoins();
            UpdateSaveError();
            if (StreamsAssets && game.Phase == Phase.Camp && campWarmup == null &&
                (world.NeedsCampScenery(game) || !journeyWarmed))
                campWarmup = StartCoroutine(WarmCamp());
            if (StreamsAssets && game.IsBattlePrompt && !battleWarmupStarted)
            {
                battleWarmupStarted = true;
                StartCoroutine(WarmBattle());
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>等待上一帧的营地节点回收后记录进入旅程的内存基线。</summary>
        private IEnumerator SampleAfterCampExit()
        {
            yield return null;
            UiPerformance.Memory("CampToJourney");
        }
#endif

        /// <summary>预先准备战斗展示资源。</summary>
        private IEnumerator WarmBattle()
        {
            yield return null;
            if (game?.IsBattlePrompt != true) yield break;
            var task = PrepareBattleAsync();
            while (!task.IsCompleted) yield return null;
            if (task.Exception != null) Debug.LogWarning(task.Exception.GetBaseException().Message);
        }

        /// <summary>预先准备营地展示资源。</summary>
        private IEnumerator WarmCamp()
        {
            // Give the camp a frame to become visible and let the first user action take priority.
            yield return null;
            while (world.NeedsCampScenery(game))
            {
                var task = world.PrepareCampSceneryAsync(game);
                while (!task.IsCompleted) yield return null;
                if (task.IsFaulted || task.IsCanceled)
                {
                    if (task.Exception != null) Debug.LogWarning(task.Exception.GetBaseException().Message);
                    campWarmup = null;
                    yield break;
                }
                if (game?.Phase == Phase.Camp && !world.NeedsCampScenery(game))
                    world.Refresh(game);
            }

            if (!journeyWarmed && game?.Phase == Phase.Camp && !busy)
            {
                var task = PrepareAddressesAsync(new[] { "UI/Views/Journey" });
                while (!task.IsCompleted) yield return null;
                journeyWarmed = task.Status == TaskStatus.RanToCompletion;
                if (task.Exception != null) Debug.LogWarning(task.Exception.GetBaseException().Message);
            }
            campWarmup = null;
        }

        /// <summary>在前台操作期间显示资源准备状态。</summary>
        /// <param name="message">要显示或返回的消息。</param>
        private void ShowAssetStatus(string message)
        {
            if (this == null) return;
            if (message == null)
            {
                if (assetStatus != null) ui.DismissContent((RectTransform)assetStatus.transform);
                assetStatus = null;
                return;
            }
            if (assetStatus == null)
                assetStatus = ui.MountContent(UiTemplate("Widgets/SaveError"), ui.Feedback).GetComponent<Text>();
            assetStatus.transform.SetAsLastSibling();
            assetStatus.text = message;
        }

        /// <summary>当前冒险场景的开窗请求，在共享下载完成后验证原窗口仍可用。</summary>
        private readonly UiOpenGate openGate = new();

        /// <summary>等待资料和资源，返回本次打开请求的明确结果。</summary>
        /// <param name="prepare">按 YooAsset 资源分组准备模板和图片。</param>
        /// <param name="open">成功后的同步绑定入口。</param>
        /// <param name="needCampProfile">是否先读取完整营地资料。</param>
        /// <param name="sampleView">需要记录首次和重复打开代价的视图，可省略。</param>
        private async Task<UiOpenResult> OpenWithAssetsAsync(Func<Action<string>, Task> prepare, Action open,
            bool needCampProfile = true, AdventureViewId? sampleView = null)
        {
            if (busy) return UiOpenResult.Busy;
            var source = ui.ActiveView;
            var sourceOwner = owner;
            long version = ui.NavigationVersion;
            // 延迟结果只能投递给原会话、原窗口和同一次导航。
            bool Current() => this != null && !leaving && source != null && source.gameObject.activeInHierarchy
                && ui.ActiveView == source && version == ui.NavigationVersion && Session != null && (ET.AdventureSession)sourceOwner == Session;
            var start = sampleView.HasValue ? UiPerformance.Begin() : default;
            busy = true;
            try
            {
                // 资料就绪后先核对发起者，避免退出后继续触发新的资源加载。
                async Task Prepare()
                {
                    if (needCampProfile && campOverview != null)
                    {
                        ShowAssetStatus("正在读取营地详情…");
                        await ET.AdventureSessionSystem.EnsureProfileAsync(Session);
                        if (!Current()) return;
                        await presentation;
                        if (!Current()) return;
                    }
                    // 共享下载在退出后仍可继续，进度仅投递给原窗口。
                    void Report(string message) { if (Current()) ShowAssetStatus(message); }
                    var task = prepare(Report);
                    if (!task.IsCompleted) ShowAssetStatus("正在加载界面资源…");
                    await task;
                }
                // 同步绑定单独计量，使下载等待与构建列表的代价可区分。
                void Show()
                {
                    ShowAssetStatus(null);
                    var bind = sampleView.HasValue ? UiPerformance.Begin() : default;
                    open();
                    if (sampleView.HasValue) UiPerformance.Opened(sampleView.Value, start, bind);
                }
                var result = await openGate.OpenAsync(Prepare, Current, Show, error =>
                {
                    Debug.LogException(error, this);
                    ShowAssetStatus("界面打开失败，请再次点击重试。");
                });
                if (result == UiOpenResult.Obsolete && this != null && !leaving) ShowAssetStatus(null);
                return result;
            }
            finally { if (this != null && !leaving) busy = false; }
        }

        /// <summary>通过已登记的资源组打开界面并返回本次结果。</summary>
        /// <param name="group">需要准备的资源组。</param>
        /// <param name="open">准备完成后执行的绑定。</param>
        /// <param name="sampleView">按需计量的视图标识。</param>
        private Task<UiOpenResult> OpenWithAssetsAsync(UiGroup group, Action open, AdventureViewId? sampleView = null) =>
            OpenWithAssetsAsync(report => PrepareUiAsync(group, report), open, sampleView: sampleView);

        /// <summary>当前错误文字实例，重试或覆盖层重建时释放。</summary>
        private Text saveErrorCaption;
        /// <summary>当前恢复按钮实例，绑定到同一个等待中的操作。</summary>
        private RectTransform saveRecovery;

        /// <summary>同步错误提示与恢复按钮，保留仍要继续播放的战斗或转盘节点。</summary>
        private void UpdateSaveError()
        {
            if (saveErrorCaption != null) ui.DismissContent((RectTransform)saveErrorCaption.transform);
            ui.CloseDialog(saveRecovery);
            saveRecovery = null;
            if (error == null) return;
            saveErrorCaption = ui.MountContent(UiTemplate("Widgets/SaveError"), ui.Feedback).GetComponent<Text>();
            saveErrorCaption.text = error;
            if (!syncRequired) return;
            saveRecovery = ui.OpenDialog(UiTemplate("Widgets/SaveRecovery"), UiDialogScope.Recovery);
            UiChild(saveRecovery, "Sync").GetComponent<Button>().onClick.AddListener(RetryProgress);
            UiChild(saveRecovery, "Back to login").GetComponent<Button>().onClick.AddListener(LeaveAdventure);
        }

        /// <summary>从界面发起玩法操作并安排结果展示。</summary>
        /// <param name="action">本次要处理的动作。</param>
        /// <param name="id">目标条目的标识。</param>
        /// <param name="option">命令的附加选项，含义由动作类型决定。</param>
        /// <param name="preserveScroll">刷新后是否保留原有阅读位置。</param>
        /// <param name="onSuccess">结果成功并可展示时执行的回调。</param>
        private void Change(JourneyAction action, int id=0, int option=0, bool preserveScroll=false,
            Action<AdventureResult> onSuccess=null) =>
            Change(new AdventureCommand(action,id,option),preserveScroll,onSuccess);

        /// <summary>从界面发起玩法操作并安排结果展示。</summary>
        /// <param name="command">一次冒险玩法命令及其输入。</param>
        /// <param name="preserveScroll">刷新后是否保留原有阅读位置。</param>
        /// <param name="onSuccess">结果成功并可展示时执行的回调。</param>
        private void Change(AdventureCommand command,bool preserveScroll=false,Action<AdventureResult> onSuccess=null)
        {
            if(busy || syncRequired) return;
            if(HasPendingJourney)
            {
                ShowAssetStatus("请先继续并结算当前冒险。");
                return;
            }
            StartCoroutine(ChangeRoutine(command,preserveScroll,onSuccess));
        }

        /// <summary>在协程中等待命令结果并刷新界面。</summary>
        /// <param name="command">一次冒险玩法命令及其输入。</param>
        /// <param name="preserveScroll">刷新后是否保留原有阅读位置。</param>
        /// <param name="onSuccess">结果成功并可展示时执行的回调。</param>
        private IEnumerator ChangeRoutine(AdventureCommand command,bool preserveScroll,Action<AdventureResult> onSuccess)
        {
            busy=true;
            var previous = displayed;
            AdventureResult result=null;
            if(command.Action==JourneyAction.ResolveEvent)
                yield return ResolveForJournal(command,reply=>result=reply);
            else yield return RunCommand(command,reply=>result=reply);
            busy=false;
            if (onSuccess == null && TryRefreshCampBalances(previous)) yield break;
            if(game.Phase!=Phase.Camp) ResetCampView();
            world.Refresh(game);
            if(result!=null && onSuccess!=null) onSuccess(result);
            else Refresh(preserveScroll);
        }

        /// <summary>重置再次进入营地时使用的界面状态。</summary>
        private void ResetCampView()
        {
            campMore=false;
            campPage=CampPage.Adventure;
            ui.ClearNavigation();
        }

        /// <summary>根据可用屏幕区域更新竖屏布局。</summary>
        private void LayoutPortrait()
        {
            bool journalAtBottom=journalScroll!=null && journalEntrance==null &&
                (journalScrollTouched ? IsJournalAtLatest() : journalFollowLatest);
            lastWidth=Screen.width;
            lastHeight=Screen.height;
            lastSafeArea=Screen.safeArea;
            var safe=lastSafeArea;
            if(safe.width<=0 || safe.height<=0) safe=new Rect(0,0,lastWidth,lastHeight);
            scaler.matchWidthOrHeight=lastWidth>lastHeight*PortraitAspect?1:0;
            Canvas.ForceUpdateCanvases();
            lastCanvasScale=canvas.scaleFactor;
            var dimensions=safe.size;
            dimensions.x=Math.Min(safe.width,safe.height*PortraitAspect);
            if(!Application.isMobilePlatform)
                dimensions.y=Math.Min(safe.height,dimensions.x/PortraitAspect);
            portrait.sizeDelta=dimensions/lastCanvasScale;
            portrait.anchoredPosition=(safe.center-new Vector2(lastWidth*.5f,lastHeight*.5f))/lastCanvasScale;
            ResizeCampMenu();
            if(journalScroll!=null) LayoutJournalStories();
            if(journalAtBottom) journalScroll.verticalNormalizedPosition=0;
        }

        /// <summary>展示玩家当前的营地页。</summary>
        private void DrawCamp()
        {
            var chapter=game.CampChapter;
            if(campPage==CampPage.Adventure) DrawCampAdventure(chapter);
            else DrawCampPage();
            if(campPage!=CampPage.Shop && campPage!=CampPage.Talent) DrawPlayerHud(true);
            DrawCampMenu();
            var gm=UiChild(overlay,"GM");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            gm.gameObject.SetActive(campPage==CampPage.Adventure);
            gm.SetAsLastSibling();
            if(IsGmPreview) UiChild(gm,"Label").GetComponent<Text>().text="GM 测试";
            gm.GetComponent<Button>().onClick.AddListener(RequestGmMenu);
#else
            gm.gameObject.SetActive(false);
#endif
            ui.RestoreNavigation();
        }

        /// <summary>展示挑战页签，并把章节入口绑定到当前导航宿主。</summary>
        private void DrawChallengePicker()
        {
            var panel=Modal(AdventureViewId.ChallengePicker, CloseCampPicker);
            UiChild(panel,"Back").GetComponent<Button>().onClick.AddListener(CloseCampPicker);
            var rest=UiChild(panel,"Rest").GetComponent<Button>();
            rest.interactable=game.Profile.stamina < game.StaminaLimit;
            rest.onClick.AddListener(()=>Change(JourneyAction.Rest,preserveScroll:true));
            UiChild(panel,"Chapters").GetComponent<Button>().onClick.AddListener(()=>ui.Navigate(DrawChapterPicker));
            CampChallenges(panel);
        }

        /// <summary>在营地面板展示当前可用的挑战入口。</summary>
        /// <param name="panel">承载本次界面内容的面板。</param>
        private void CampChallenges(RectTransform panel)
        {
            for(int mode=1;mode<=8;mode++)
            {
                int selected=mode;
                var tab=UiChild(panel,"Modes/Mode "+mode).GetComponent<Button>();
                tab.interactable=challengeTab!=mode;
                tab.onClick.AddListener(()=>{challengeTab=selected;Refresh();});
            }
            var scroll=UiChild(panel,"List").GetComponent<ScrollRect>();
            StartCoroutine(RestoreScroll(scroll, ui.TrackScroll(scroll)));
            var list=scroll.content;
            if(challengeTab==7)
            {
                LabelRow(list,$"今日活跃 {game.ActivityPoints}/{game.ActivityLimit}");
                foreach(var reward in game.ActivityRewards)
                    ListButton(list,$"{reward.threshold} 活跃 · "+(game.ActivityClaimed(reward)?"已领取":"领取奖励"),()=>Change(JourneyAction.ClaimActivity,reward.id,preserveScroll:true),game.CanClaimActivity(reward));
                return;
            }
            var choices=game.ChallengeChoices(challengeTab).ToArray();
            if(challengeTab==1 && game.NextTowerChest is TowerChest chest)
            {
                string prize=$"{game.ItemName(chest.reward.id)} ×{chest.reward.count}";
                ListButton(list,$"{chest.name}塔顶宝箱 · {prize}",()=>Change(JourneyAction.ClaimTowerChest,chest.tower,preserveScroll:true),
                    game.CanClaimTowerChest);
            }
            if(choices.Length==0) LabelRow(list,challengeTab==6?"今日远征已完成":"已完成全部挑战");
            foreach(var choice in choices)
            {
                string requirement=game.Profile.highest<choice.unlock?$"第 {choice.unlock} 章解锁":
                    choice.ticketId!=0?$"{game.ItemName(choice.ticketId)} {game.RemainingDungeonTickets(choice)}/{choice.ticketLimit}":$"{choice.fee} 体力";
                ListButton(list,$"{choice.name} · {requirement}",()=>Change(JourneyAction.StartChallenge,choice.id,choice.mode),game.CanStartChallenge(choice));
            }
        }

        /// <summary>根据旅程阶段更新场景、状态栏与操作按钮。</summary>
        private void DrawJourney()
        {
            DrawPlayerHud(false);
            var run=game.Run;
            var stats=UiChild(overlay,"Stats");
            experienceCaption=UiChild(stats,"Experience/Track/Value").GetComponent<Text>();
            experienceFill=UiChild(stats,"Experience/Track/Fill").GetComponent<Image>();
            healthCaption=UiChild(stats,"Health/Track/Value").GetComponent<Text>();
            healthFill=UiChild(stats,"Health/Track/Fill").GetComponent<Image>();
            healthPercent=UiChild(stats,"Health percent").GetComponent<Text>();
            attackCaption=UiChild(stats,"Attack/Track/Value").GetComponent<Text>();
            defenceCaption=UiChild(stats,"Defence/Track/Value").GetComponent<Text>();
            ShowJournalStats(journalPreviousStats ?? ReadJournalStats());
            bool fight=game.Phase==Phase.Battle;
            var settings=UiChild(overlay,"Settings").GetComponent<Button>();
            settings.interactable=fight || !busy;
            settings.onClick.AddListener(()=>{if(fight) ToggleBattlePause(); else OpenRetreat();});
            if(fight)
            {
                battleHeader=UiChild(overlay,"Battle Header");
                roundCaption=UiChild(battleHeader,"Round").GetComponent<Text>();
                roundCaption.text=$"回合 {Math.Max(1,run.round)}/{game.RoundLimit}";
                damageCaption=UiChild(battleHeader,"Damage").GetComponent<Text>();
                var speedControl=UiChild(overlay,"Speed");
                speedControl.GetComponent<Button>().onClick.AddListener(ToggleBattleSpeed);
                speedCaption=UiChild(speedControl,"Value").GetComponent<Text>();
                speedCaption.text="x"+speed;
                battleHeader.gameObject.SetActive(!world.HasEncounterIntro);
                speedCaption.transform.parent.gameObject.SetActive(!world.HasEncounterIntro);
            }
            else
            {
                var days=UiChild(overlay,"Day");
                var challenge=game.ActiveChallenge;
                int milestone=(run.dailyLoop?challenge.rewardStage:game.Chapter.rewardStage).FirstOrDefault(d=>d>run.stage);
                string path=run.stage<7 && run.replayOpening ? "天    ⚑ 1     ? 6     ⚔ 7    •••    ◆ "+milestone
                    : $"天    ⚑ {Math.Max(1,run.stage)}    •••    ◆ {Math.Max(run.stage,milestone)}";
                if(challenge!=null && !run.dailyLoop)
                    path=$"{challenge.name} · {Math.Max(1,run.stage)} / {game.StageCount}";
                UiChild(days,"Value").GetComponent<Text>().text=path;
                days.gameObject.SetActive(true);
            }

            if(run.stage>0 || run.journal.Count>0)
            {
                DrawJourneyJournal(run);
            }
            if(journalEntrance==null) FinishJournalPresentation();
            if(run.challengeMode==0 && game.DamageStatisticsUnlocked &&
                (fight || game.Phase==Phase.Trail || game.Phase==Phase.Event))
                AddDamageStatisticsEntry(overlay,false);
            if(game.Phase==Phase.Skill)
            {
                if(game.CurrentSkillOffer!=SkillOfferOrigin.Begin) JourneyButton("下一天",null,false);
                DrawSkills();
                return;
            }
            if(game.Phase==Phase.Result){DrawResult();return;}
            if(game.HasWheel)
            {
                if(run.wheelOpened) DrawWheel();
                else
                {
                    string action=string.IsNullOrEmpty(game.WheelAction) || game.WheelAction=="离开"?"打开转盘":game.WheelAction;
                    var controls=InstantiateUi("Widgets/WheelActions",overlay);
                    BindJourneyChoice(controls,"Left",null,()=>Change(JourneyAction.SkipWheel));
                    BindJourneyChoice(controls,"Right",action,()=>Change(JourneyAction.OpenWheel));
                }
                return;
            }

            if(fight || busy)
                JourneyButton(fight?"战斗中":"移动中",null,fight,ongoing:true);
            else if(game.HasJourneyChoice)
            {
                bool shop=run.eventKind==7;
                bool fork=run.eventKind==2;
                string action=shop?$"补给 · {game.JourneySupplyPrice} 金币":fork?"调查":"抛竿";
                bool available=!shop || game.CanBuyJourneySupplies;
                if(shop)
                    UiChild(overlay,"Supplies").GetComponent<Text>().text=$"旅途金币 {run.gold}"+(available?"":" · 金币不足");
                var controls=InstantiateUi("Widgets/ChoiceActions",overlay);
                BindJourneyChoice(controls,"Left",action,()=>Change(JourneyAction.ResolveEvent),available);
                BindJourneyChoice(controls,"Right",fork?"绕行":"离开",()=>Change(JourneyAction.ResolveEvent,option:1));
            }
            else if(game.Phase==Phase.Event)
            {
                bool encounter=game.IsBattlePrompt;
                bool rest=run.eventKind==8;
                JourneyButton(encounter?"战斗":rest?"休息":"继续",()=>Change(JourneyAction.ResolveEvent),encounter,rest:rest);
            }
            else if(game.CanSettleDaily)
            {
                var controls=InstantiateUi("Widgets/ExpeditionActions",overlay);
                BindJourneyChoice(controls,"Left",null,()=>Change(JourneyAction.SettleDaily));
                BindJourneyChoice(controls,"Right",null,()=>StartCoroutine(Walk()));
            }
            else JourneyButton("下一天",()=>StartCoroutine(Walk()),false);
        }

        /// <summary>绑定按钮文字、可用状态与点击回调。</summary>
        /// <param name="image">要更新的图像控件。</param>
        /// <param name="action">本次要处理的动作。</param>
        /// <param name="enabled">是否启用该项功能或显示。</param>
        internal static Button BindButton(Graphic image,Action action,bool enabled=true)
        {
            image.raycastTarget=true;
            var button=image.GetComponent<Button>();
            button.interactable=enabled;
            button.onClick.AddListener(()=>action());
            return button;
        }

        /// <summary>绑定当前旅程选择项的显示和行为。</summary>
        /// <param name="controls">参与绑定的一组显示或交互控件。</param>
        /// <param name="side">所在侧或对应边距。</param>
        /// <param name="label">显示标签或文字控件。</param>
        /// <param name="action">本次要处理的动作。</param>
        /// <param name="available">当前可用的条目或状态。</param>
        private static void BindJourneyChoice(RectTransform controls,string side,string label,Action action,bool available=true)
        {
            var face=UiChild(controls,side+"/Face");
            if(label!=null) UiChild(face,"Label").GetComponent<Text>().text=label;
            var button=face.GetComponent<Button>();
            button.interactable=available;
            button.onClick.AddListener(()=>action());
        }

        /// <summary>生成当前阶段使用的旅程操作按钮。</summary>
        /// <param name="label">显示标签或文字控件。</param>
        /// <param name="action">本次要处理的动作。</param>
        /// <param name="battle">是否采用战斗状态。</param>
        /// <param name="ongoing">当前是否仍在进行中。</param>
        /// <param name="rest">休整或剩余部分的输入。</param>
        private void JourneyButton(string label,Action action,bool battle,bool ongoing=false,bool rest=false)
        {
            var root=InstantiateUi("Widgets/JourneyAction",overlay);
            root.name=label;
            string state=ongoing?(battle?"Fighting":"Walking"):rest?"Rest":battle?"Battle":"Next";
            var face=UiChild(root,state);
            UiChild(root,"Next").gameObject.SetActive(state=="Next");
            face.gameObject.SetActive(true);
            UiChild(face,"Label").GetComponent<Text>().text=label;
            if(state=="Fighting") battleDots=UiChild(face,"Dots").GetComponent<Text>();
            if(state=="Walking") journalTravelFill=UiChild(face,"Progress/Fill").GetComponent<Image>();
            var button=UiChild(root,"Frame").GetComponent<Button>();
            button.enabled=action!=null;
            if(action!=null)
            {
                button.targetGraphic=face.GetComponent<Image>();
                button.interactable=journalEntrance==null;
                button.onClick.AddListener(()=>{if(journalEntrance==null) action();});
                journalAction=button;
            }
        }

        /// <summary>根据当前生命值更新血条和数值。</summary>
        /// <param name="health">参与展示或结算的生命值。</param>
        private void UpdateJourneyHealth(int health)
        {
            displayedHp=health;
            float fraction=Mathf.Clamp01(health/(float)Math.Max(1,displayedMaxHp));
            healthCaption.text=$"{health}/{displayedMaxHp}";
            healthPercent.text=$"{Mathf.RoundToInt(fraction*100)}%";
            healthFill.fillAmount=fraction;
        }

        /// <summary>播放行进过程并等待下一个旅途节点。</summary>
        private IEnumerator Walk()
        {
            if(busy || syncRequired || game.Phase!=Phase.Trail) yield break;
            busy=true;
            FollowLatestJournal();
            world.BeginWalk(game.Run.seed,game.Run.stage+1);
            if(game.UsesJourneyMovement && !world.IsSeaJourney) PlayJourneyAudio("Steps");
            Refresh();
            while(world.JourneyProgress<1)
            {
                if(journalTravelFill!=null)
                    journalTravelFill.fillAmount=world.JourneyProgress;
                yield return null;
            }
            yield return ResolveForJournal(new AdventureCommand(JourneyAction.Advance));
            busy=false;
            world.Refresh(game);
            Refresh();
        }

        /// <summary>结算本次旅途事件并准备对应的日志表现。</summary>
        /// <param name="command">一次冒险玩法命令及其输入。</param>
        /// <param name="completed">成功接纳结果后执行的界面回调。</param>
        private IEnumerator ResolveForJournal(AdventureCommand command,Action<AdventureResult> completed=null)
        {
            FollowLatestJournal();
            var before=ReadJournalStats();
            yield return RunCommand(command,result=>
            {
                if(result!=null && game.Phase==Phase.Trail) journalPreviousStats=before;
                completed?.Invoke(result);
            });
        }

        /// <summary>切换战斗回放的暂停状态。</summary>
        private void ToggleBattlePause()
        {
            paused=!paused;
            if(roundCaption!=null) roundCaption.text=paused?"暂停":$"回合 {Math.Max(1,game.Run.round)}/{game.RoundLimit}";
        }

        /// <summary>切换回合演出的播放速度。</summary>
        private void ToggleBattleSpeed()
        {
            speed=speed==1?2:1;
            speedCaption.text="x"+speed;
        }

        /// <summary>按战斗播放速度等待指定时长，并处理暂停。</summary>
        /// <param name="seconds">等待或演出的时长，单位为秒。</param>
        private IEnumerator WaitForBattle(float seconds)
        {
            while(seconds>0)
            {
                yield return null;
                seconds-=BattleTimeStep;
            }
        }

        /// <summary>申请一次回合结算，再按战报依次播放起手、弹道、命中与收招；动画期间阻止重复发起下一回合。</summary>
        private IEnumerator PlayRound()
        {
            if(busy || syncRequired || game.Phase!=Phase.Battle) yield break;
            busy=playingBattle=true;
            float approach=world.BeginEncounterApproach();
            if(approach>0)
            {
                while(world.IsEncounterApproaching) yield return null;
                speedCaption?.transform.parent.gameObject.SetActive(true);
                yield return WaitForBattle(world.PlayFightBanner());
                world.ShowBattleBars();
                battleHeader?.gameObject.SetActive(true);
            }
            // Resolve and save once. The presentation consumes the outcome without writing to the save.
            if(game.DamageStatisticsUnlocked)
                displayedBattleStatistics=new List<BattleStatistic>(game.Run.battleStatistics);
            var beforeRound=ReadJournalStats();
            int roundLimit=game.RoundLimit;
            RoundPlayback report=null;
            yield return RunCommand(new AdventureCommand(JourneyAction.PlayRound),result=>report=result?.round);
            if(report==null)
            {
                busy=playingBattle=false;
                displayedBattleStatistics=null;
                world.Refresh(game);
                Refresh();
                yield break;
            }
            if(report.outcome==BattleRoundOutcome.Victory && game.Phase==Phase.Trail)
            {
                beforeRound.hp=game.Run.hp;
                journalPreviousStats=beforeRound;
            }
            if(roundCaption!=null) roundCaption.text=$"回合 {report.number}/{roundLimit}";
            int damageHits=0;
            foreach(var row in report.actions)
            {
                var action=row.ToAction();
                string skillName=action.SkillId==0?null:game.FindSkill(action.SkillId).name;
                float windup=world.BeginAction(action,skillName);
                if(windup>0) yield return WaitForBattle(windup);
                float flight=world.LaunchActionProjectile(action);
                if(flight>0) yield return WaitForBattle(flight);
                world.ShowAction(action);
                if(displayedBattleStatistics!=null) BattleStatistic.Record(displayedBattleStatistics,action);
                if(action.Source<0 && action.Target>=0 && action.Amount>0 && damageCaption!=null)
                    damageCaption.text=(++damageHits).ToString();
                if(action.Target==CombatAction.Hero && healthCaption!=null && targetHp!=action.TargetHp)
                {
                    previousHp=displayedHp;
                    targetHp=action.TargetHp;
                    healthChangeElapsed=0;
                }
                bool strike=(windup+flight)>0 && (action.Amount>0 || action.Absorbed>0);
                if(strike) PlayJourneyAudio("Impact");
                yield return WaitForBattle(world.ActionRecovery(action,windup+flight));
                world.EndAction();
            }
            world.UpdateRage(game.RageFill);
            float finishDelay=report.outcome==BattleRoundOutcome.Continue?.12f:Mathf.Max(.35f,world.BattleExitRecovery);
            yield return WaitForBattle(finishDelay);
            if(report.outcome==BattleRoundOutcome.Victory) PlayJourneyAudio("Victory");
            busy=playingBattle=false;
            displayedBattleStatistics=null;
            if(report.outcome!=BattleRoundOutcome.Continue) world.Refresh(game,report.outcome==BattleRoundOutcome.NextWave);
            if(game.Phase==Phase.Battle)
            {
                UpdateJournal(game.Run);
                UpdateSaveError();
            }
            else Refresh();
        }

        /// <summary>播放当前旅程事件对应的声音。</summary>
        /// <param name="name">需要查找或展示的名称。</param>
        private void PlayJourneyAudio(string name)
        {
            var clip = GameAssets.Load<AudioClip>("Audio/" + name);
            if (clip != null) audioSource.PlayOneShot(clip);
        }

        /// <summary>创建并挂载当前界面的弹窗预制体。</summary>
        /// <param name="name">需要查找或展示的名称。</param>
        /// <param name="back">可选的返回动作，结算等强制流程可省略。</param>
        private RectTransform Modal(AdventureViewId name, Action back = null) => UiChild(OpenPageDialog(name, back),"Content");

        /// <summary>在当前页面的模态栈实例化已经预加载的窗口。</summary>
        /// <param name="name">Views 下的预制体名称。</param>
        /// <param name="back">返回时执行的业务动作，空值时必须通过窗口内操作继续。</param>
        private RectTransform OpenPageDialog(AdventureViewId name, Action back = null) =>
            ui.OpenDialog(ViewPrefab(name), UiDialogScope.Page, back);

        /// <summary>显示本局冒险结算。</summary>
        private void DrawResult()
        {
            var run=game.Run;
            if(!run.sweep && run.challengeMode==0)
            {
                DrawAdventureResult(run);
                return;
            }
            var panel=Modal(AdventureViewId.ChallengeResult);
            var art=UiChild(panel,"Artwork").GetComponent<RawImage>();
            art.texture=world.Texture(run.won?"Chest":"Camp");
            art.enabled=art.texture!=null;
            UiChild(panel,"Heading").GetComponent<Text>().text=run.sweep?"扫荡完成":run.won?"冒险胜利":"旅程结束";
            UiChild(panel,"Balance").GetComponent<Text>().text=$"金币 +{run.gold+run.milestoneGold}  ·  体力 {game.Profile.stamina}/{game.StaminaLimit}";
            UiChild(panel,"Loot").GetComponent<Text>().text=string.Join("  ·  ",run.loot.Take(5).Select(x=>$"{game.ItemName(x.id)} ×{x.count}"));
            UiChild(panel,"Return").GetComponent<Button>().onClick.AddListener(()=>Change(JourneyAction.ReturnToCamp));
        }

        /// <summary>打开结束本次冒险的确认界面。</summary>
        private void OpenRetreat()
        {
            RectTransform window = null;
            // 恢复仅弹出撤退窗口，保留下层旅途页和日志位置。
            void Resume()
            {
                if (busy) return;
                paused=false;
                ui.CloseDialog(window);
            }
            // 原窗口保留到命令确认，以便断线时在恢复层重试。
            void Retreat()
            {
                if (busy) return;
                paused=false;
                Change(JourneyAction.Abandon);
            }
            Action gm = null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            gm = RequestGmMenu;
#endif
            window=OpenPageDialog(AdventureViewId.Retreat, Resume);
            paused=true;
            window.GetComponent<RetreatDialogView>().Bind(Resume, Retreat, LeaveAdventure, gm);
        }

        /// <summary>恢复列表之前记录的滚动位置。</summary>
        /// <param name="scroll">当前滚动控件或滚动状态。</param>
        /// <param name="value">当前操作需要读取或应用的值。</param>
        private IEnumerator RestoreScroll(ScrollRect scroll,float value)
        {
            yield return null;
            if(scroll!=null) scroll.verticalNormalizedPosition=value;
        }

        /// <summary>取得或创建列表中的一行布局。</summary>
        /// <param name="list">承载或保存条目的列表。</param>
        /// <param name="height">目标区域的高度。</param>
        private RectTransform Row(RectTransform list,int height)
        {
            var row=InstantiateUi("Widgets/ListRow",list);
            row.GetComponent<LayoutElement>().preferredHeight=height;
            return row;
        }

        /// <summary>在列表中显示文字行。</summary>
        /// <param name="list">承载或保存条目的列表。</param>
        /// <param name="label">显示标签或文字控件。</param>
        private void LabelRow(RectTransform list,string label)
        {
            var row=InstantiateUi("Widgets/ListLabel",list);
            var text=UiChild(row,"Label").GetComponent<Text>();
            text.font=font;
            text.text=FormatUiText(label);
        }

        /// <summary>将一项可点击操作挂载到列表。</summary>
        /// <param name="list">承载或保存条目的列表。</param>
        /// <param name="label">显示标签或文字控件。</param>
        /// <param name="action">本次要处理的动作。</param>
        /// <param name="enabled">是否启用该项功能或显示。</param>
        private void ListButton(RectTransform list,string label,Action action,bool enabled)
        {
            var row=InstantiateUi("Widgets/ListAction",list);
            BindUiButton(row,label,action,enabled);
        }

        /// <summary>为动态内容准备布局节点。</summary>
        /// <param name="name">需要查找或展示的名称。</param>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="bounds">用于定位或裁剪的边界。</param>
        internal static RectTransform NewRect(string name,RectTransform parent,(float x, float y, float right, float top) bounds)
        {
            var (x, y, right, top) = bounds;
            var rt=InstantiateUi("Widgets/Rect",parent);
            rt.name=name;
            PlaceUi(rt,x,y,right,top);
            return rt;
        }

        /// <summary>从 Views 目录取得已准备好的界面模板，实例由调用方所属宿主管理。</summary>
        /// <param name="name">需要查找或展示的名称。</param>
        internal static RectTransform ViewPrefab(AdventureViewId name) => UiTemplate("Views/" + name);

        /// <summary>从指定父节点取得命名子控件。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="path">要访问的文件或资源路径。</param>
        internal static RectTransform UiChild(RectTransform parent,string path) =>
            parent.Find(path) as RectTransform ?? throw new InvalidOperationException($"UI Prefab {parent.name} 缺少节点 {path}");

        /// <summary>在指定父节点下实例化可复用的界面部件。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="path">要访问的文件或资源路径。</param>
        /// <param name="name">需要查找或展示的名称。</param>
        internal static RectTransform MountPart(RectTransform parent,string path,string name=null)
        {
            int separator=path.IndexOf('/');
            var source=UiChild(UiTemplate("Parts/"+path.Substring(0,separator)),path.Substring(separator+1));
            var instance=Instantiate(source,parent,false);
            instance.name=name??source.name;
            return instance;
        }

        /// <summary>挂载面板预制体并设置布局。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="path">要访问的文件或资源路径。</param>
        /// <param name="color">显示时采用的颜色。</param>
        internal static RectTransform MountPanel(RectTransform parent,string path,Color color)
        {
            var panel=MountPart(parent,path);
            panel.GetComponent<Image>().color=color;
            return panel;
        }

        /// <summary>挂载文字部件并应用显示参数。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="path">要访问的文件或资源路径。</param>
        /// <param name="value">当前操作需要读取或应用的值。</param>
        /// <param name="size">目标元素的尺寸。</param>
        /// <param name="color">显示时采用的颜色。</param>
        /// <param name="alignment">文字或内容的对齐方式。</param>
        /// <param name="style">当前控件或效果的样式。</param>
        /// <param name="strokeAlpha">文字描边的透明度。</param>
        /// <param name="selectedFont">此控件实际采用的字体。</param>
        internal static Text MountText(RectTransform parent,string path,string value=null,int? size=null,Color? color=null,
            TextAnchor? alignment=null,FontStyle? style=null,float? strokeAlpha=null,Font selectedFont=null)
        {
            var text=MountPart(parent,path).GetComponent<Text>();
            if(value!=null) text.text=FormatUiText(value);
            if(size.HasValue)
            {
                text.fontSize=size.Value;
                text.resizeTextMinSize=Math.Min(text.resizeTextMinSize,size.Value);
                text.resizeTextMaxSize=size.Value;
            }
            if(color.HasValue) text.color=color.Value;
            if(alignment.HasValue) text.alignment=alignment.Value;
            if(style.HasValue) text.fontStyle=style.Value;
            if(selectedFont!=null) text.font=selectedFont;
            if(strokeAlpha.HasValue)
            {
                var outline=text.GetComponent<GameTextOutline>();
                var ink=outline.effectColor;
                ink.a=strokeAlpha.Value;
                outline.effectColor=ink;
            }
            return text;
        }

        /// <summary>挂载使用 Sprite 的图片部件。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="path">要访问的文件或资源路径。</param>
        /// <param name="sprite">要绑定的精灵图像。</param>
        /// <param name="sliced">是否按九宫格方式拉伸图像。</param>
        /// <param name="viewportScale">从设计尺寸换算到视口的比例。</param>
        /// <param name="color">显示时采用的颜色。</param>
        private Image MountSprite(RectTransform parent,string path,string sprite=null,bool sliced=false,bool viewportScale=false,Color? color=null) =>
            widgets.MountSprite(parent, path, sprite, sliced, viewportScale, color);

        /// <summary>挂载显示纹理的 RawImage 部件。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="path">要访问的文件或资源路径。</param>
        /// <param name="texture">需要绘制或采样的纹理。</param>
        internal static RawImage MountRaw(RectTransform parent,string path,Texture texture=null)
        {
            var image=MountPart(parent,path).GetComponent<RawImage>();
            if(texture!=null)
            {
                image.texture=texture;
                image.enabled=true;
            }
            return image;
        }

        /// <summary>挂载用于容纳动态条目的列表。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="path">要访问的文件或资源路径。</param>
        private RectTransform MountList(RectTransform parent,string path)
        {
            var scroll=MountPart(parent,path).GetComponent<ScrollRect>();
            StartCoroutine(RestoreScroll(scroll, ui.TrackScroll(scroll)));
            return scroll.content;
        }

        /// <summary>挂载按钮并绑定文字与交互。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="path">要访问的文件或资源路径。</param>
        /// <param name="action">本次要处理的动作。</param>
        /// <param name="enabled">是否启用该项功能或显示。</param>
        /// <param name="label">显示标签或文字控件。</param>
        /// <param name="name">需要查找或展示的名称。</param>
        /// <param name="viewportScale">从设计尺寸换算到视口的比例。</param>
        /// <param name="color">显示时采用的颜色。</param>
        /// <param name="labelColor">标签文字的颜色。</param>
        private Button MountButton(RectTransform parent,string path,Action action,bool enabled=true,string label=null,string name=null,
            bool viewportScale=false,Color? color=null,Color? labelColor=null) =>
            widgets.MountButton(parent, path, action, enabled, label, name, viewportScale, color, labelColor);

        /// <summary>按名称复用的界面模板。</summary>
        private static readonly Dictionary<string,RectTransform> UiPrefabs=new Dictionary<string,RectTransform>();

        /// <summary>查找指定的界面模板。</summary>
        /// <param name="path">要访问的文件或资源路径。</param>
        private static RectTransform UiTemplate(string path)
        {
            if(!UiPrefabs.TryGetValue(path,out var prefab) || prefab==null)
            {
                var asset=GameAssets.Load<GameObject>("UI/"+path);
                prefab=asset==null?null:asset.GetComponent<RectTransform>();
                if(prefab==null) throw new InvalidOperationException("找不到 UI Prefab UI/"+path);
                UiPrefabs[path]=prefab;
            }
            return prefab;
        }

        /// <summary>将界面模板实例化到给定父节点。</summary>
        /// <param name="path">要访问的文件或资源路径。</param>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        internal static RectTransform InstantiateUi(string path,RectTransform parent)
        {
            var prefab=UiTemplate(path);
            var instance=Instantiate(prefab,parent,false);
            instance.name=prefab.name;
            return instance;
        }

        /// <summary>设置界面部件的位置与尺寸。</summary>
        /// <param name="rt">参与布局的 RectTransform。</param>
        /// <param name="x">横向位置或偏移。</param>
        /// <param name="y">纵向位置或偏移。</param>
        /// <param name="right">布局的右侧边界。</param>
        /// <param name="top">布局的上侧边界。</param>
        private static void PlaceUi(RectTransform rt,float x,float y,float right,float top)
        {
            rt.anchorMin=new Vector2(x,y);
            rt.anchorMax=new Vector2(right,top);
            rt.offsetMin=Vector2.zero;
            rt.offsetMax=Vector2.zero;
        }

        /// <summary>更新界面图形的着色。</summary>
        /// <param name="rgb">颜色的 RGB 分量。</param>
        internal static Color Tint(int rgb)=>new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);

        /// <summary>配置面板的布局和外观。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="color">显示时采用的颜色。</param>
        /// <param name="bounds">用于定位或裁剪的边界。</param>
        internal static RectTransform Panel(RectTransform parent,Color color,(float x, float y, float right, float top) bounds)
        {
            var (x, y, right, top) = bounds;
            var rt=InstantiateUi("Widgets/Panel",parent);
            PlaceUi(rt,x,y,right,top);
            var image=rt.GetComponent<Image>();
            image.color=color;
            image.raycastTarget=false;
            return rt;
        }

        /// <summary>在指定布局位置显示图像。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        /// <param name="texture">需要绘制或采样的纹理。</param>
        /// <param name="bounds">用于定位或裁剪的边界。</param>
        internal static RawImage ImageAt(RectTransform parent,Texture texture,(float x, float y, float right, float top) bounds)
        {
            var (x, y, right, top) = bounds;
            var rt=InstantiateUi("Widgets/Art",parent);
            PlaceUi(rt,x,y,right,top);
            var image=rt.GetComponent<RawImage>();
            image.texture=texture;
            image.raycastTarget=false;
            image.enabled=texture!=null;
            return image;
        }

        // Imported descriptions can contain escaped line breaks alongside rich-text tags.
        /// <summary>设置文字控件的字体、对齐与显示样式。</summary>
        /// <param name="text">要显示或格式化的文字。</param>
        internal static string FormatUiText(string text) =>
            text?.Replace(@"\r\n","\n").Replace(@"\n","\n").Replace(@"\r","\n")??string.Empty;

        /// <summary>将点击行为绑定到现有按钮。</summary>
        /// <param name="node">当前操作的节点。</param>
        /// <param name="label">显示标签或文字控件。</param>
        /// <param name="action">本次要处理的动作。</param>
        /// <param name="enabled">是否启用该项功能或显示。</param>
        private void BindUiButton(RectTransform node,string label,Action action,bool enabled)
        {
            var button=node.GetComponent<Button>();
            button.interactable=enabled;
            button.onClick.AddListener(()=>action());
            var text=UiChild(node,"Label").GetComponent<Text>();
            text.font=font;
            text.text=FormatUiText(label);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>选关菜单支持的调试模式。</summary>
        private static readonly int[] GmModes={0,1,2,3,4,5,6,8};
        /// <summary>当前会话是否正在预览临时测试进度。</summary>
        private bool IsGmPreview => Session?.Preview != null;
        /// <summary>调试菜单的界面节点。</summary>
        private RectTransform gmMenu;
        /// <summary>打开调试菜单的待处理标记与正常冒险原有的暂停状态。</summary>
        private bool gmRequested, normalBattlePaused;
        /// <summary>所选调试模式与进入调试前的战斗速度。</summary>
        private int gmMode, normalBattleSpeed;

        /// <summary>记录打开调试选关界面的请求。</summary>
        private void RequestGmMenu() => gmRequested=true;

        /// <summary>根据请求状态更新调试菜单。</summary>
        private void UpdateGmMenu()
        {
            if(!busy && Input.GetKeyDown(KeyCode.F10))
            {
                if(gmMenu!=null) { if (ui.ActiveView == gmMenu) CloseGmMenu(); }
                else gmRequested=!gmRequested;
            }
            if(!gmRequested || busy || game==null) return;
            gmRequested=false;
            _ = OpenWithAssetsAsync(UiGroup.Developer, DrawGmMenu);
        }

        /// <summary>绘制调试选关入口。</summary>
        private void DrawGmMenu()
        {
            EventSystem.current?.SetSelectedGameObject(null);
            gmMenu=ui.OpenDialog(ViewPrefab(AdventureViewId.GmPicker), UiDialogScope.Scene, CloseGmMenu);
            var panel=UiChild(gmMenu,"Content");
            // 在调试面板的预制体层级中按名称查找按钮。
            Button Control(string name) => UiChild(panel,name).GetComponent<Button>();
            Control("Close").onClick.AddListener(CloseGmMenu);
            string session=!IsGmPreview?"从当前角色创建临时测试":
                game.Run!=null?$"临时测试档 · 当前种子 {game.Run.seed}":"正在使用临时测试档";
            UiChild(panel,"Session").GetComponent<Text>().text=session;

            var search=UiChild(panel,"Search").GetComponent<InputField>();
            var seedField=UiChild(panel,"Seed").GetComponent<InputField>();
            var rows=UiChild(panel,"Levels");
            var message=UiChild(panel,"Message").GetComponent<Text>();
            int page=0;

            // 刷新调试选关的可选条目。
            void DrawRows()
            {
                string query=search.text.Trim();
                bool byId=int.TryParse(query,NumberStyles.Integer,CultureInfo.InvariantCulture,out int id);
                var matches=game.GmLevels(gmMode)
                    .Where(level=>byId?level.id==id:level.name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)
                    .OrderBy(level=>level.id).ToArray();
                int pageSize=rows.childCount;
                if(pageSize==0) throw new InvalidOperationException("GM 选关 Prefab 缺少关卡行");
                int pageCount=Math.Max(1,(matches.Length+pageSize-1)/pageSize);
                page=Mathf.Clamp(page,0,pageCount-1);
                for(int index=0;index<pageSize;index++)
                {
                    var row=(RectTransform)rows.GetChild(index);
                    var button=row.GetComponent<Button>();
                    button.onClick.RemoveAllListeners();
                    int position=page*pageSize+index;
                    row.gameObject.SetActive(position<matches.Length);
                    if(position>=matches.Length) continue;
                    var level=matches[position];
                    BindUiButton(row,$"{level.id}  {level.name}",()=>
                    {
                        string seedText=seedField.text.Trim();
                        int seed=Environment.TickCount;
                        if(seedText.Length>0 && !int.TryParse(seedText,NumberStyles.Integer,CultureInfo.InvariantCulture,out seed))
                        {
                            message.text="种子须为 32 位整数。";
                            return;
                        }
                        StartGmRun(level.id,seed);
                    },true);
                }
                message.text=matches.Length==0?"该玩法下没有找到关卡。":
                    $"{(gmMode==0?"普通章节":Adventure.ChallengeName(gmMode))} · {matches.Length} 关 · 第 {page+1}/{pageCount} 页";
            }

            for(int index=0;index<GmModes.Length;index++)
            {
                int mode=GmModes[index];
                Control("Mode "+index).onClick.AddListener(()=>
                {
                    gmMode=mode;
                    page=0;
                    search.SetTextWithoutNotify("");
                    DrawRows();
                });
            }
            search.onValueChanged.AddListener(_=>{page=0;DrawRows();});
            Control("Previous").onClick.AddListener(()=>{page--;DrawRows();});
            Control("Next").onClick.AddListener(()=>{page++;DrawRows();});
            var exit=Control("Exit test");
            exit.gameObject.SetActive(IsGmPreview);
            exit.onClick.AddListener(ExitGmRun);
            DrawRows();
        }

        /// <summary>关闭调试菜单并恢复界面。</summary>
        private void CloseGmMenu()
        {
            ui.CloseDialog(gmMenu);
            gmMenu=null;
        }

        /// <summary>进入选定的调试关卡。</summary>
        /// <param name="id">目标条目的标识。</param>
        /// <param name="seed">用于复现随机序列的种子。</param>
        private async void StartGmRun(int id,int seed)
        {
            if(busy) return;
            var gmOwner=owner;
            var menu = gmMenu;
            var source=Session.Saved.Game;
            int mode=gmMode;
            Adventure test;
            busy=true;
            try
            {
                if(mode!=0) await GameAssets.PrepareChallengeConfigAsync(ShowAssetStatus);
                if(this==null || (ET.AdventureSession)gmOwner==null || menu != ui.ActiveView) return;
                test=source.CreateGmRun(mode,id,seed);
                if(test==null) return;
                // A GM run executes commands locally, so keep all debug map and rig choices available.
                await GameAssets.PrepareGmAssetsAsync();
            }
            catch(Exception exception)
            {
                if(this!=null) Debug.LogException(exception,this);
                return;
            }
            finally
            {
                if(this!=null)
                {
                    busy=false;
                    ShowAssetStatus(null);
                }
            }
            if(this==null || (ET.AdventureSession)gmOwner==null || menu != ui.ActiveView) return;
            if(!IsGmPreview)
            {
                normalBattlePaused=paused && game.Phase==Phase.Battle;
                normalBattleSpeed=speed;
            }
            CloseGmMenu();
            paused=false;
            speed=1;
            SwitchGmAdventure(test);
        }

        /// <summary>退出调试冒险并恢复正常冒险状态。</summary>
        private void ExitGmRun()
        {
            if(busy) return;
            lastCampMap = null;
            CloseGmMenu();
            paused=normalBattlePaused;
            speed=normalBattleSpeed;
            SwitchGmAdventure(null);
        }

        /// <summary>切换调试期间界面所使用的冒险实例。</summary>
        /// <param name="adventure">承载本局状态与规则的冒险实例。</param>
        private void SwitchGmAdventure(Adventure adventure)
        {
            journalPreviousStats=null;
            ResetCampView();
            audioSource.Stop();
            ET.AdventureSessionSystem.SetPreview(Session, adventure);
            if(paused && roundCaption!=null) roundCaption.text="暂停";
        }
#endif
    }
}
