using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using static CapybaraRebuild.GameAssets;

namespace CapybaraRebuild
{
    public sealed partial class AdventureScreen
    {
        /// <summary>当前会话采用的配置目录。</summary>
        private AdventureCatalog catalog;
        /// <summary>界面展示的玩家名称。</summary>
        private string displayName = "冒险家";
        /// <summary>与服务端同步修订号并重试命令的会话。</summary>
        private AdventureSession session;
        /// <summary>退出冒险后返回上层的回调。</summary>
        private Action leaveAdventure;
        /// <summary>界面是否仍需同步服务端状态。</summary>
        private bool syncRequired;
        /// <summary>进入营地时收到的精简摘要。</summary>
        private ET.CampOverviewData campOverview;
        /// <summary>恢复存档时应展示的阶段。</summary>
        private Phase resumePhase;
        /// <summary>需要完整营地资料时使用的读取委托。</summary>
        private Func<Task<(Profile Profile, long Revision, long Day, Phase Resume)>> readCampProfile;

        /// <summary>用登录后的营地摘要准备首屏；地图和角色可以先使用所选章节及宠物绘制。</summary>
        /// <param name="catalog">与当前会话版本匹配的配置目录。</param>
        /// <param name="view">要更新的界面或显示实例。</param>
        /// <param name="report">可选的进度回调，接收供界面展示的状态文字。</param>
        public static async Task<Adventure> PrepareCampEntryAsync(AdventureCatalog catalog, ET.CampOverviewData view,
            Action<string> report = null)
        {
            await PrepareAdventureConfigAsync(report);
            await PrepareUiAsync(UiGroup.Camp, report);
            // Map and actor renderers only need the selected chapter and pet from the save.
            var profile = new Profile { campChapter = view.ChapterId, highest = view.ChapterId,
                petId = view.PetId, stamina = view.Stamina, gold = view.Gold };
            return new Adventure(catalog.Data, new Save { profile = profile }, null);
        }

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
            OpenWithAssets(() => PrepareSkillViewAsync(game, learned: true), () =>
            {
                if (parent != null && parent.gameObject.activeInHierarchy) DrawLearnedSkills(parent);
            });

        /// <summary>将营地首屏绑定到本次登录会话，并在支持的平台启动后台资源下载。</summary>
        /// <param name="activeCatalog">当前会话已选定的配置目录。</param>
        /// <param name="camp">当前营地摘要或场景状态。</param>
        /// <param name="overview">登录后取得的营地摘要。</param>
        /// <param name="snapshotRevision">响应快照对应的服务端修订号。</param>
        /// <param name="readProfile">获取完整营地资料的委托。</param>
        /// <param name="send">向服务端发送命令的委托。</param>
        /// <param name="leave">离开冒险后的回调。</param>
        /// <param name="playerName">玩家名称。</param>
        public void Bind(AdventureCatalog activeCatalog, Adventure camp, ET.CampOverviewData overview, long snapshotRevision,
            Func<Task<(Profile Profile, long Revision, long Day, Phase Resume)>> readProfile,
            Func<AdventureCommand, long, string, Task<AdventureReply>> send, Action leave, string playerName)
        {
            InitializeView();
            if (world == null) throw new InvalidOperationException("Adventure scene is missing its serialized references.");
            catalog = activeCatalog;
            session = new AdventureSession(snapshotRevision, send);
            leaveAdventure = leave;
            displayName = playerName;
            game = camp;
            campOverview = overview;
            resumePhase = (Phase)overview.ResumePhase;
            readCampProfile = readProfile;
            syncRequired = false;
            error = null;
            world.Refresh(game);
            Refresh();
            if (SupportsBackgroundDownloads)
                StartCoroutine(DownloadCampBundles(camp));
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

        /// <summary>是否有尚未结束、可以继续的冒险。</summary>
        private bool HasPendingJourney
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (normalAdventure != null) return false;
#endif
                return resumePhase != Phase.Camp;
            }
        }

        /// <summary>首屏只有营地摘要；第一次需要完整角色资料时读取存档并替换临时营地状态。</summary>
        private async Task EnsureCampProfileAsync()
        {
            if (campOverview == null) return;
            var details = await readCampProfile();
            if (this == null) return;

            game = new Adventure(catalog.Data, new Save { profile = details.Profile }, null,
                AdventureSession.GameDayClock(details.Day));
            session.Revision = details.Revision;
            resumePhase = details.Resume;
            campOverview = null;
            world.Refresh(game);
        }

        /// <summary>从已保存的旅程继续显示当前进度。</summary>
        private void ResumeJourney()
        {
            if (!HasPendingJourney) return;
            Adventure journey = null;
            long restoredRevision = 0;
            OpenWithAssets(async () =>
            {
                var reply = await session.RequestSnapshotAsync();
                if (reply.Error != 0) throw new InvalidOperationException(reply.Message);
                journey = await AdventureSession.ReadSnapshotAsync(catalog, reply, ShowAssetStatus);
                await PrepareViewAsync(journey, ShowAssetStatus);
                restoredRevision = reply.Revision;
            }, () =>
            {
                session.Revision = restoredRevision;
                game = journey;
                campOverview = null;
                resumePhase = Phase.Camp;
                ResetCampView();
                world.Refresh(game);
                Refresh();
            }, needCampProfile: false);
        }

        /// <summary>发送命令并准备回包对应的界面资源。两者都成功后才接纳快照，失败时保留重试入口。</summary>
        /// <param name="command">一次冒险玩法命令及其输入。</param>
        /// <param name="completed">成功接纳结果后执行的界面回调。</param>
        /// <param name="onSuccess">结果成功并可展示时执行的回调。</param>
        private IEnumerator RunCommand(AdventureCommand command, Action<AdventureResult> completed, Action<AdventureResult> onSuccess = null)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (normalAdventure != null)
            {
                completed(game.Execute(command, Environment.TickCount));
                yield break;
            }
#endif
            var task = session.SendOrRetryAsync(command, onSuccess);
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted || task.IsCanceled)
            {
                error = "连接中断。可重试同步，或返回登录继续旅程。";
                syncRequired = true;
                if (task.Exception != null) Debug.LogWarning(task.Exception.GetBaseException().Message);
                completed(null);
                yield break;
            }

            var reply = task.Result;
            if (string.IsNullOrEmpty(reply.StateJson))
            {
                error = string.IsNullOrWhiteSpace(reply.Message) ? "服务器未返回进度，请重试同步。" : reply.Message;
                syncRequired = true;
                completed(null);
                yield break;
            }

            var readSnapshot = AdventureSession.ReadSnapshotAsync(catalog, reply, ShowAssetStatus);
            while (!readSnapshot.IsCompleted) yield return null;
            ShowAssetStatus(null);
            Adventure next;
            AdventureResult result = null;
            try
            {
                next = readSnapshot.GetAwaiter().GetResult();
                error = reply.Error == 0 ? null : reply.Message;
                if (reply.Error == 0)
                    result = string.IsNullOrEmpty(reply.ResultJson) ? new AdventureResult() :
                        AdventureCatalog.Read<AdventureResult>(reply.ResultJson);
            }
            catch (Exception exception)
            {
                error = "无法读取服务器进度，请重新登录。";
                syncRequired = true;
                Debug.LogException(exception);
                completed(null);
                yield break;
            }

            var prepare = PrepareViewAsync(next, ShowAssetStatus);
            if (!prepare.IsCompleted && assetStatus == null) ShowAssetStatus("正在加载下一段游戏资源…");
            while (!prepare.IsCompleted) yield return null;
            ShowAssetStatus(null);
            if (prepare.IsFaulted || prepare.IsCanceled)
            {
                error = "旅程资源加载失败，请重试同步。";
                syncRequired = true;
                if (prepare.Exception != null) Debug.LogWarning(prepare.Exception.GetBaseException().Message);
                completed(null);
                yield break;
            }

            game = next;
            campOverview = null;
            resumePhase = Phase.Camp;
            session.AcceptSnapshot(reply.Revision);
            syncRequired = false;
            completed(result);
        }

        /// <summary>有未确认操作时重试并恢复原成功回调，否则请求快照以刷新界面。</summary>
        private IEnumerator SyncProgress()
        {
            if (busy) yield break;
            busy = true;
            var onSuccess = session.PendingSuccess;
            AdventureResult result = null;
            yield return RunCommand(new AdventureCommand(JourneyAction.Snapshot), reply => result = reply);
            busy = false;
            world.Refresh(game);
            if (result != null && onSuccess != null) onSuccess(result);
            else Refresh(true);
        }

        /// <summary>退出冒险并通知发起该界面的调用方。</summary>
        private void LeaveAdventure()
        {
            if (busy) return;
            busy = true;
            if (leaveAdventure != null) leaveAdventure();
            else SceneManager.LoadScene("main");
        }
    }
}
