using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading.Tasks;
using CapybaraRebuild;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using YooAsset.Editor;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

namespace GameNetty.Editor
{
    /// <summary>提供编辑器菜单，用于构建、上传和本地运行资源包。</summary>
    internal static class GameNettyAssetMenus
    {
        /// <summary>资源构建菜单的注册路径。</summary>
        private const string BuildMenu = "GameNetty/YooAsset/Build Content";
        /// <summary>上传菜单的注册路径。</summary>
        private const string UploadMenu = "GameNetty/YooAsset/Build and Upload to COS...";
        /// <summary>本地构建菜单路径。</summary>
        private const string LocalBuildMenu = "GameNetty/YooAsset/Build Local Bundles";
        /// <summary>构建并运行本地包的菜单路径。</summary>
        private const string LocalBuildAndPlayMenu = "GameNetty/YooAsset/Build and Play Local Bundles";
        /// <summary>再次运行最近本地包的菜单路径。</summary>
        private const string LocalReplayMenu = "GameNetty/YooAsset/Play Last Local Bundles";
        /// <summary>切换本地资源模式的菜单路径。</summary>
        private const string LocalPlayModeMenu = "GameNetty/YooAsset/Use Local Bundles in Editor";
        /// <summary>本地验证启动时使用的场景。</summary>
        private const string MainScene = "Assets/Scenes/main.unity";
        /// <summary>发布脚本输出中标记结构化进度的前缀。</summary>
        private const string PublishProgressPrefix = "GAMENETTY_COS_PROGRESS ";
        /// <summary>编辑器当前是否已有上传任务。</summary>
        private static bool uploading;

        /// <summary>判断编辑器是否允许开始构建或发布。</summary>
        [MenuItem(BuildMenu, true)]
        [MenuItem(UploadMenu, true)]
        [MenuItem(LocalBuildMenu, true)]
        [MenuItem(LocalBuildAndPlayMenu, true)]
        private static bool CanWork() => !uploading && !EditorApplication.isCompiling &&
            !EditorApplication.isPlayingOrWillChangePlaymode && !BuildPipeline.isBuildingPlayer;

        /// <summary>检查上一次本地构建能否再次运行。</summary>
        [MenuItem(LocalReplayMenu, true)]
        private static bool CanReplay() => CanWork() && Directory.Exists(GameAssets.EditorLastLocalPackage);

        /// <summary>同步本地运行菜单的勾选或可用状态。</summary>
        [MenuItem(LocalPlayModeMenu, true)]
        private static bool ValidateLocalPlayMode()
        {
            Menu.SetChecked(LocalPlayModeMenu, GameAssets.EditorLocalBundlesEnabled);
            return CanWork();
        }

        /// <summary>切换编辑器使用本地资源包的选项。</summary>
        [MenuItem(LocalPlayModeMenu)]
        private static void ToggleLocalPlayMode()
        {
            GameAssets.EditorLocalBundlesEnabled = !GameAssets.EditorLocalBundlesEnabled;
            Menu.SetChecked(LocalPlayModeMenu, GameAssets.EditorLocalBundlesEnabled);
        }

        /// <summary>构建微信资源并进入上传确认流程。</summary>
        [MenuItem(UploadMenu)]
        private static async void BuildAndUpload()
        {
            if (!CanWork())
                return;

            try
            {
                BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
                string platform = GameNettyAssetBuild.GetReleasePlatform(target);
                string directory = GameNettyAssetBuild.BuildRelease();
                string version = GameNettyAssetBuild.CheckPackage(directory, target);
                string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                string workspace = Path.GetDirectoryName(project);
                string destination = GetCosRoot(platform);
                if (string.IsNullOrWhiteSpace(destination))
                {
                    EditorUtility.DisplayDialog("资源已构建",
                        $"{platform} / {version}\n当前平台未配置 COS 地址。\n{directory}", "确定");
                    return;
                }

                if (!EditorUtility.DisplayDialog("确认发布到 COS",
                    $"平台 {platform}\n版本 {version}\n{destination}\n\n上传完成并通过读取校验后，将切换线上版本。",
                    "上传并切换版本", "仅保留本地包"))
                    return;

                uploading = true;
                EditorApplication.LockReloadAssemblies();
                try
                {
                    string logDirectory = Path.Combine(workspace, "Logs", "asset-release");
                    Directory.CreateDirectory(logDirectory);
                    string log = Path.Combine(logDirectory, $"cos-{platform}-{version}-{DateTime.UtcNow:yyyyMMdd-HHmmssfff}.log");
                    Debug.Log($"开始上传 YooAsset {version}。日志 {log}");
                    try
                    {
                        int exit = await PublishWithProgress(workspace, directory, destination, version, log);
                        if (exit != 0)
                            throw new InvalidOperationException($"COS 发布未通过校验（退出码 {exit}）。");

                        Debug.Log($"YooAsset {platform} {version} 已发布，并通过线上版本校验。{log}");
                        ShowPublishResult("发布完成", $"{platform} / {version}\n{destination}", log);
                    }
                    catch (Exception error)
                    {
                        Debug.LogError($"{error}\n上传日志 {log}");
                        ShowPublishResult("发布失败", error.Message, log);
                    }
                }
                finally
                {
                    uploading = false;
                    EditorApplication.UnlockReloadAssemblies();
                }
            }
            catch (Exception error)
            {
                ShowError("构建或发布失败", error);
            }
        }

        /// <summary>为本机生成可验证的资源包。</summary>
        [MenuItem(LocalBuildMenu)]
        private static void BuildLocal()
        {
            if (!CanWork() || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            try
            {
                string directory = BuildHostBundles();
                string version = ValidateAndRememberLocal(directory);
                EditorUtility.DisplayDialog("本地资源已构建并校验", $"{version}\n{directory}", "确定");
            }
            catch (Exception error)
            {
                ShowError("本地资源验证失败", error);
            }
        }

        /// <summary>构建本机资源后进入验证场景。</summary>
        [MenuItem(LocalBuildAndPlayMenu)]
        private static void BuildAndPlayLocal()
        {
            if (!CanWork() || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            try
            {
                PlayLocal(BuildHostBundles());
            }
            catch (Exception error)
            {
                ShowError("本地资源验证失败", error);
            }
        }

        /// <summary>复用上次本地构建进入验证。</summary>
        [MenuItem(LocalReplayMenu)]
        private static void PlayLastLocal()
        {
            if (!CanReplay() || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            try
            {
                string directory = GameAssets.EditorLastLocalPackage;
                try
                {
                    ValidateAndRememberLocal(directory);
                }
                catch (Exception error) when (error is IOException or InvalidDataException)
                {
                    Debug.LogWarning($"上次本地包无法用于当前客户端，将重新构建。\n{error.Message}");
                    directory = BuildHostBundles();
                    ValidateAndRememberLocal(directory);
                }
                EnterLocalPlay(directory);
            }
            catch (Exception error)
            {
                ShowError("本地资源验证失败", error);
            }
        }

        /// <summary>构建本地运行所需的 Host 模式资源包。</summary>
        private static string BuildHostBundles()
        {
            BuildTarget target = GameAssets.EditorHostTarget;
            if (target == BuildTarget.NoTarget || !BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
                throw new InvalidOperationException($"请先安装此编辑器对应的 Standalone 构建模块（{target}）。");

            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "GameNetty", "LocalBundles"));
            return GameNettyAssetBuild.BuildPackage(target, output, GameNettyAssetBuild.NewVersion(),
                EBuildinFileCopyOption.None);
        }

        /// <summary>使用选定的本地资源包启动验证。</summary>
        /// <param name="directory">需要读取或匹配的目录。</param>
        private static void PlayLocal(string directory)
        {
            ValidateAndRememberLocal(directory);
            EnterLocalPlay(directory);
        }

        /// <summary>设置验证入口并切换到运行模式。</summary>
        /// <param name="directory">需要读取或匹配的目录。</param>
        private static void EnterLocalPlay(string directory)
        {
            EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
            SessionState.SetString(GameAssets.EditorLocalPackageKey, directory);
            EditorApplication.isPlaying = true;
        }

        /// <summary>验证本地资源包后记录其目录。</summary>
        /// <param name="directory">需要读取或匹配的目录。</param>
        private static string ValidateAndRememberLocal(string directory)
        {
            string version = GameNettyAssetBuild.CheckPackage(directory, GameAssets.EditorHostTarget, local: true);
            GameAssets.EditorLastLocalPackage = directory;
            return version;
        }

        /// <summary>注册编辑器进入运行模式时的资源检查。</summary>
        [InitializeOnLoadMethod]
        private static void RegisterPlayChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode)
                    SessionState.EraseString(GameAssets.EditorLocalPackageKey);
                if (state != PlayModeStateChange.ExitingEditMode || !GameAssets.EditorLocalBundlesEnabled ||
                    !string.IsNullOrEmpty(SessionState.GetString(GameAssets.EditorLocalPackageKey, string.Empty)))
                    return;

                try
                {
                    GameNettyAssetBuild.CheckLocalManifest(GameAssets.EditorLastLocalPackage);
                }
                catch (Exception error)
                {
                    EditorApplication.isPlaying = false;
                    Debug.LogException(error);
                    EditorUtility.DisplayDialog("本地资源包无法运行",
                        $"{error.Message}\n\n请从 GameNetty → YooAsset → Build and Play Local Bundles 重建并运行。", "确定");
                }
            };
        }

        /// <summary>解析当前平台对应的 COS 发布根地址。</summary>
        /// <param name="platform">构建或读取资源时使用的平台。</param>
        private static string GetCosRoot(string platform)
        {
            var file = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Resources/GameAssetDelivery.json");
            var settings = file == null ? null : JsonUtility.FromJson<CosSettings>(file.text);
            string value = platform == "WeixinMiniGame" && !string.IsNullOrWhiteSpace(settings?.weixinCosRoot)
                ? settings.weixinCosRoot : settings?.cosRoot;
            if (string.IsNullOrWhiteSpace(value))
                return null;
            if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out Uri uri) || uri.Scheme != Uri.UriSchemeHttps ||
                !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
                throw new InvalidOperationException("GameAssetDelivery.json 的 COS 地址无效。");
            return uri.AbsoluteUri.TrimEnd('/');
        }

        /// <summary>运行发布任务并在编辑器显示上传进度。</summary>
        /// <param name="workspace">构建过程使用的工作目录。</param>
        /// <param name="directory">需要读取或匹配的目录。</param>
        /// <param name="destination">期望到达的终点。</param>
        /// <param name="version">构建或校验所用的资源版本。</param>
        /// <param name="log">记录发布脚本输出的日志。</param>
        private static async Task<int> PublishWithProgress(string workspace, string directory, string destination,
            string version, string log)
        {
            var updates = new ConcurrentQueue<string>();
            int progressId = Progress.Start($"COS 上传 {version}", "校验本地资源包");
            Progress.Status status = Progress.Status.Failed;

            // 刷新上传进度的显示。
            void Refresh()
            {
                string latest = null;
                while (updates.TryDequeue(out string update))
                    latest = update;
                if (latest == null)
                    return;

                var progress = JsonUtility.FromJson<PublishProgress>(latest);
                if (progress != null)
                    Progress.Report(progressId, Mathf.Clamp01(progress.percent / 100f), progress.detail);
            }

            EditorApplication.update += Refresh;
            try
            {
                int exit = await Task.Run(() => Publish(workspace, directory, destination, log, updates));
                Refresh();
                if (exit == 0)
                    status = Progress.Status.Succeeded;
                return exit;
            }
            finally
            {
                EditorApplication.update -= Refresh;
                Progress.Finish(progressId, status);
            }
        }

        /// <summary>调用发布脚本并收集执行结果。</summary>
        /// <param name="workspace">构建过程使用的工作目录。</param>
        /// <param name="directory">需要读取或匹配的目录。</param>
        /// <param name="destination">期望到达的终点。</param>
        /// <param name="log">记录发布脚本输出的日志。</param>
        /// <param name="updates">需要应用的一组更新。</param>
        private static int Publish(string workspace, string directory, string destination, string log,
            ConcurrentQueue<string> updates)
        {
            string script = Path.Combine(workspace, "Publish-GameAssetsToCos.ps1");
            var start = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{script}\" " +
                    $"-BuildDirectory \"{Path.GetFullPath(directory)}\" -CosRoot \"{destination}\" " +
                    $"-LogPath \"{log}\" -EmitProgressEvents",
                WorkingDirectory = workspace,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var writer = new StreamWriter(log) { AutoFlush = true };
            using var process = new Process { StartInfo = start };
            // 从发布输出中记录进度或日志。
            void Record(string line)
            {
                if (line == null)
                    return;
                if (line.StartsWith(PublishProgressPrefix, StringComparison.Ordinal))
                {
                    updates.Enqueue(line.Substring(PublishProgressPrefix.Length));
                    return;
                }
                lock (writer)
                    writer.WriteLine(line);
            }
            process.OutputDataReceived += (_, args) => Record(args.Data);
            process.ErrorDataReceived += (_, args) => Record(args.Data);
            if (!process.Start())
                throw new InvalidOperationException($"无法启动 COS 发布脚本。{script}");
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            process.WaitForExit();
            return process.ExitCode;
        }

        /// <summary>展示本次发布的结果。</summary>
        /// <param name="title">页面或条目的标题。</param>
        /// <param name="message">要显示或返回的消息。</param>
        /// <param name="log">记录发布脚本输出的日志。</param>
        private static void ShowPublishResult(string title, string message, string log)
        {
            string detail = $"{message}\n\n日志 {log}";
            if (File.Exists(log))
            {
                if (EditorUtility.DisplayDialog(title, detail, "打开日志", "关闭"))
                    EditorUtility.OpenWithDefaultApp(log);
            }
            else
            {
                EditorUtility.DisplayDialog(title, detail, "关闭");
            }
        }

        /// <summary>在编辑器中报告资源操作失败。</summary>
        /// <param name="title">页面或条目的标题。</param>
        /// <param name="error">失败时使用的错误信息或错误码。</param>
        private static void ShowError(string title, Exception error)
        {
            Debug.LogException(error);
            EditorUtility.DisplayDialog(title, error.Message, "确定");
        }

        /// <summary>保存发布工具读取的 COS 根地址。</summary>
        [Serializable]
        private sealed class CosSettings
        {
            /// <summary>常规平台的 COS 发布根地址。</summary>
            public string cosRoot = "";
            /// <summary>微信小游戏的 COS 发布根地址。</summary>
            public string weixinCosRoot = "";
        }

        /// <summary>将发布脚本的输出转换为编辑器显示的进度。</summary>
        [Serializable]
        private sealed class PublishProgress
        {
            /// <summary>当前发布进度的百分数。</summary>
            public int percent = 0;
            /// <summary>当前阶段显示的上传明细。</summary>
            public string detail = "";
        }
    }
}
