using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using ET;
using UnityEngine;
using UnityEngine.SceneManagement;
using static CapybaraRebuild.GameAssets;

namespace CapybaraRebuild
{
    public sealed partial class AdventureScreen
    {
        /// <summary>绑定时捕获的 ET 会话引用，退出登录后自动失效。</summary>
        private EntityRef<AdventureSession> owner;
        /// <summary>当前界面已准备好资源的快照，在新场景资源完成前继续绘制。</summary>
        private AdventureSnapshot displayed;
        /// <summary>本次状态提交触发的表现加载，失败时只重试这部分工作。</summary>
        private Task presentation = Task.CompletedTask;
        /// <summary>本界面所属的活动会话。</summary>
        private AdventureSession Session => owner;
        /// <summary>当前显示的首屏资料，完整读档后为空。</summary>
        private CampSummary campOverview => displayed?.Overview;
        /// <summary>营地入口当前展示的待恢复阶段。</summary>
        private Phase resumePhase => displayed?.Resume ?? Phase.Camp;
        /// <summary>当前展示的玩家名称。</summary>
        private string displayName = "冒险家";
        /// <summary>关闭场景并返回登录界面的回调。</summary>
        private Action leaveAdventure;
        /// <summary>正在等待用户重试，用于阻止新操作并允许退出。</summary>
        private bool syncRequired;
        /// <summary>已开始退出，阻止重复卸载场景。</summary>
        private bool leaving;

        /// <summary>进入营地前准备首屏 Prefab 和公共控件。</summary>
        /// <param name="report">可选的资源加载进度回调。</param>
        public static Task PrepareCampEntryAsync(Action<string> report = null) => PrepareUiAsync(UiGroup.Camp, report);

        /// <summary>为即将显示的玩法界面准备所需资源。</summary>
        /// <param name="adventure">承载本局状态与规则的冒险实例。</param>
        /// <param name="report">可选的进度回调，接收供界面展示的状态文字。</param>
        private static async Task PrepareViewAsync(Adventure adventure, Action<string> report = null)
        {
            if (adventure.Phase == Phase.Camp) return;

            await PrepareUiAsync(UiGroup.Journey, report);
            switch (adventure.Phase)
            {
                case Phase.Skill:
                    await PrepareSkillViewAsync(adventure, learned: false, report);
                    break;
                case Phase.Battle:
                    await PrepareBattleAsync(report);
                    break;
                case Phase.Result:
                    await PrepareUiAsync(UiGroup.Result, report);
                    break;
            }
            if (adventure.HasWheel)
                await PrepareUiAsync(UiGroup.Wheel, report);

            await WorldView.PrepareAssetsAsync(adventure, report);
        }

        /// <summary>收集本次选技需要的图像并等待加载。</summary>
        /// <param name="adventure">承载本局状态与规则的冒险实例。</param>
        /// <param name="learned">已学习的技能或学习状态。</param>
        /// <param name="report">可选的进度回调，接收供界面展示的状态文字。</param>
        private static async Task PrepareSkillViewAsync(Adventure adventure, bool learned, Action<string> report = null)
        {
            await PrepareUiAsync(UiGroup.Skills, report);
            var addresses = new List<string>();
            if (learned)
            {
                foreach (int id in adventure.Run.skills)
                    AddSkillArt(id);
            }
            else
            {
                string model = adventure.Run.challengeOptionType switch
                {
                    1 => "EventAngel", 2 => "EventDemon", 3 => "EventBox", _ => null
                };
                if (model != null)
                {
                    addresses.AddRange(ActorAnimationGraphic.ActorAssetAddresses(model));
                    addresses.Add("Reference/AdventureVictory/SpinePremultiplied");
                }
                if (adventure.Run.challengeOptionType != 3 || adventure.Run.challengeBoxOpened)
                    foreach (int id in adventure.Run.choices)
                        AddSkillArt(id);
            }
            await PrepareAddressesAsync(addresses, report);

            // 收集单个技能关联的展示资源地址。
            void AddSkillArt(int id)
            {
                var skill = adventure.FindSkill(id);
                if (skill == null) return;
                addresses.Add($"{SkillUiPath}{skill.iconAtlasId}/{skill.icon}");
                if (skill.badgeAtlasId > 0 && !string.IsNullOrEmpty(skill.badge))
                    addresses.Add($"{SkillUiPath}{skill.badgeAtlasId}/{skill.badge}");
            }
        }

        /// <summary>打开本局已学技能列表。</summary>
        /// <param name="parent">实例化或布局时使用的父节点。</param>
        private void OpenLearnedSkills(RectTransform parent) =>
            _ = OpenWithAssetsAsync(_ => PrepareSkillViewAsync(game, learned: true), () =>
            {
                if (parent != null && parent.gameObject.activeInHierarchy) DrawLearnedSkills();
            });

        /// <summary>绑定当前登录的已提交状态，此后按主场景事件更新。</summary>
        /// <param name="session">已完成营地首屏读档的会话。</param>
        /// <param name="leave">退出场景并释放登录会话的回调。</param>
        /// <param name="playerName">顶部栏显示的角色名称。</param>
        public void Bind(AdventureSession session, Action leave, string playerName)
        {
            InitializeView();
            if (world == null) throw new InvalidOperationException("Adventure scene is missing its serialized references.");
            owner = session;
            session.AddComponent<AdventurePresentationComponent>().Screen = this;
            leaveAdventure = leave;
            displayName = playerName;
            displayed = session.Current;
            error = null;
            world.Refresh(game);
            Refresh();
            if (SupportsBackgroundDownloads)
                StartCoroutine(DownloadCampBundles(game));
            ui.AttachManager(session.Root().GetComponent<UiManagerComponent>(), CanNavigateBack);
        }

        /// <summary>资源等待期间允许返回原窗口，其余前台业务操作仍保持互斥。</summary>
        private bool CanNavigateBack() => !leaving && (!busy || openGate.WaitingForAssets);

        /// <summary>解除本界面对 ET 事件的绑定，场景加载的迟到结果也会因引用失效而丢弃。</summary>
        private void Unbind()
        {
            if (ui != null) ui.DetachManager();
            var session = Session;
            if (session != null && session.GetComponent<AdventurePresentationComponent>()?.Screen == this)
                session.RemoveComponent<AdventurePresentationComponent>();
            owner = default;
            openGate.CheckSource();
        }

        /// <summary>收到已提交事件后准备对应表现。命令协程在资源就绪后继续原来的战报或奖励演出。</summary>
        /// <param name="kind">此次提交的业务来源。</param>
        internal void OnStateChanged(AdventureChange kind) =>
            presentation = Session == null ? Task.FromException(new OperationCanceledException("登录会话已关闭。")) :
                PresentAsync(Session.Current, kind);

        /// <summary>等待新快照的表现资源，仍属于同一会话及同一快照时才切换画面。</summary>
        /// <param name="snapshot">事件对应的已提交快照。</param>
        /// <param name="kind">资料刷新、恢复旅程或命令等来源。</param>
        private async Task PresentAsync(AdventureSnapshot snapshot, AdventureChange kind)
        {
            if (kind == AdventureChange.Command || kind == AdventureChange.Restore)
            {
                var prepare = PrepareViewAsync(snapshot.Game, ShowAssetStatus);
                if (!prepare.IsCompleted) ShowAssetStatus("正在加载旅程资源…");
                await prepare;
            }
            if (this == null || Session?.Current != snapshot) throw new OperationCanceledException("界面绑定已失效。");
            var previous = displayed;
            displayed = snapshot;
            if (!busy && TryRefreshCampBalances(previous)) return;
            if (kind == AdventureChange.Profile || !busy) world.Refresh(game);
            if (!busy) Refresh(true);
            else if (kind == AdventureChange.Profile) RefreshPlayerHudValues();
        }

        /// <summary>进入营地后负责分级下载的后台任务。</summary>
        private YooAsset.ResourceDownloaderOperation backgroundDownload;

        /// <summary>让营地先绘制一帧，随后按高、低优先级下载；前台操作需要资源时暂停接纳新的后台请求。</summary>
        /// <param name="camp">当前营地摘要或场景状态。</param>
        private IEnumerator DownloadCampBundles(Adventure camp)
        {
            yield return null; // Let the interactive camp draw before querying the manifest.
            foreach (bool highPriority in new[] { true, false })
            {
                string tier = highPriority ? "high" : "low";
                int retryDelay = 5;
                while (true)
                {
                    backgroundDownload = CreateCampBackgroundDownload(highPriority, camp);
                    Debug.Log($"[BundlePrefetch] {tier}: {backgroundDownload.TotalDownloadCount} bundles, {backgroundDownload.TotalDownloadBytes} bytes");
                    backgroundDownload.BeginDownload();
                    // Pause admission only. YooAsset keeps in-flight transfers running, so an
                    // interactive load can still join a file already being downloaded.
                    while (!backgroundDownload.IsDone)
                    {
                        if (busy || WorldLoadsPending) backgroundDownload.PauseDownload();
                        else backgroundDownload.ResumeDownload();
                        yield return null;
                    }
                    if (backgroundDownload.Status == YooAsset.EOperationStatus.Succeed) break;
                    Debug.LogWarning($"[BundlePrefetch] {tier}: {backgroundDownload.Error}; retry in {retryDelay}s");
                    yield return new WaitForSecondsRealtime(retryDelay);
                    retryDelay = Math.Min(120, retryDelay * 2);
                }
                Debug.Log($"[BundlePrefetch] {tier} complete");
                yield return null;
            }
            backgroundDownload = null;
        }

        /// <summary>营地入口是否有尚未结束的旅程。</summary>
        private bool HasPendingJourney => resumePhase != Phase.Camp;

        /// <summary>从营地继续已保存的旅程。</summary>
        private void ResumeJourney()
        {
            if (!busy && HasPendingJourney) StartCoroutine(ResumeJourneyRoutine());
        }

        /// <summary>等待完整快照及资源就绪，再从营地切换至恢复的阶段。</summary>
        private IEnumerator ResumeJourneyRoutine()
        {
            busy = true;
            yield return RunCommand(new AdventureCommand(JourneyAction.Snapshot), null);
            busy = false;
            ResetCampView();
            world.Refresh(game);
            Refresh();
        }

        /// <summary>等待命令确认，再等待该提交触发的表现加载；重试后继续原战报或奖励协程。</summary>
        /// <param name="command">首次提交的冒险操作及业务参数。</param>
        /// <param name="completed">资源就绪后交付一次结果，业务拒绝时传入空值，纯读档可省略。</param>
        private IEnumerator RunCommand(AdventureCommand command, Action<AdventureResult> completed)
        {
            bool retry = false;
            (AdventureResult Result, string Error) outcome;
            while (true)
            {
                var request = Session.ExecuteAsync(command, retry, ShowAssetStatus);
                while (!request.IsCompleted) yield return null;
                if (request.Status == TaskStatus.RanToCompletion)
                {
                    outcome = request.Result;
                    break;
                }
                yield return WaitForRetry(request, "连接中断，请重试同步。");
                retry = true;
            }

            // 从这里起数据已确认。原协程保留战报、转盘落点和完成回调，只重试当前快照的资源。
            while (true)
            {
                var prepare = presentation;
                while (!prepare.IsCompleted) yield return null;
                if (prepare.Status == TaskStatus.RanToCompletion) break;
                yield return WaitForRetry(prepare, "旅程资源加载失败，请重试。");
                OnStateChanged(command.Action == JourneyAction.Snapshot ? AdventureChange.Restore : AdventureChange.Command);
            }
            ShowAssetStatus(null);
            error = outcome.Error;
            completed?.Invoke(outcome.Result);
        }

        /// <summary>保持当前操作独占界面，显示重试和退出入口，直到玩家选择恢复。</summary>
        /// <param name="failed">已失败或取消的请求或资源任务。</param>
        /// <param name="message">恢复面板的说明。</param>
        private IEnumerator WaitForRetry(Task failed, string message)
        {
            ShowAssetStatus(null);
            var cause = failed.Exception?.GetBaseException();
            if (cause != null) Debug.LogWarning(cause.Message);
            error = cause == null ? message : message + " " + cause.Message;
            syncRequired = true;
            UpdateSaveError();
            while (syncRequired || leaving) yield return null;
        }

        /// <summary>恢复正在等待的协程，释放本次错误提示和恢复按钮。</summary>
        private void RetryProgress()
        {
            if (!syncRequired || leaving) return;
            syncRequired = false;
            error = null;
            UpdateSaveError();
        }

        /// <summary>退出冒险并通知发起该界面的调用方。</summary>
        private void LeaveAdventure()
        {
            if (leaving || (busy && !syncRequired && !openGate.WaitingForAssets)) return;
            leaving = busy = true;
            Unbind();
            if (leaveAdventure != null) leaveAdventure();
            else SceneManager.LoadScene("main");
        }
    }
}
