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
        private AdventureCatalog catalog;
        private string displayName = "冒险家";
        private AdventureSession session;
        private Action leaveAdventure;
        private bool syncRequired;
        private ET.CampOverviewData campOverview;
        private Phase resumePhase;
        private Func<Task<(Profile Profile, long Revision, long Day, Phase Resume)>> readCampProfile;

        /// <summary>用登录后的营地摘要准备首屏；地图和角色可以先使用所选章节及宠物绘制。</summary>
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

            void AddSkillArt(int id)
            {
                var skill = adventure.FindSkill(id);
                if (skill == null) return;
                addresses.Add($"{SkillUiPath}{skill.iconAtlasId}/{skill.icon}");
                if (skill.badgeAtlasId > 0 && !string.IsNullOrEmpty(skill.badge))
                    addresses.Add($"{SkillUiPath}{skill.badgeAtlasId}/{skill.badge}");
            }
        }

        private void OpenLearnedSkills(RectTransform parent) =>
            OpenWithAssets(() => PrepareSkillViewAsync(game, learned: true), () =>
            {
                if (parent != null && parent.gameObject.activeInHierarchy) DrawLearnedSkills(parent);
            });

        /// <summary>将营地首屏绑定到本次登录会话，并在支持的平台启动后台资源下载。</summary>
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

        private YooAsset.ResourceDownloaderOperation backgroundDownload;

        /// <summary>让营地先绘制一帧，随后按高、低优先级下载；前台操作需要资源时暂停接纳新的后台请求。</summary>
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

        private void LeaveAdventure()
        {
            if (busy) return;
            busy = true;
            if (leaveAdventure != null) leaveAdventure();
            else SceneManager.LoadScene("main");
        }
    }
}
