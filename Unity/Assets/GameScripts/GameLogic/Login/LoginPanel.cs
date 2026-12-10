using System;
using System.Linq;
using System.Collections;
using System.Threading.Tasks;
using CapybaraRebuild;
using ET;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Scene = ET.Scene;
using UnityScene = UnityEngine.SceneManagement.Scene;

/// <summary>登录场景的入口，负责账号交互、会话建立以及进入或退出冒险场景。</summary>
public class LoginPanel : MonoBehaviour
{
    /// <summary>团结账号登录模式绑定的账号输入框。</summary>
    public InputField account;
    /// <summary>触发进入游戏的按钮。</summary>
    public Button loginBtn;
    
    /// <summary>展示资源准备进度或登录失败原因的文本。</summary>
    [SerializeField] private Text feedback;
    /// <summary>账号输入区的标题。</summary>
    [SerializeField] private Text accountLabel;
    /// <summary>登录按钮的文字。</summary>
    [SerializeField] private Text loginLabel;
    /// <summary>正常进度提示使用的颜色。</summary>
    private static readonly Color FeedbackColor = new Color32(174, 200, 183, 255);
    /// <summary>失败提示使用的颜色。</summary>
    private static readonly Color ErrorColor = new Color32(246, 159, 148, 255);
    /// <summary>登录请求进行中时阻止重复提交。</summary>
    private bool loggingIn;
    /// <summary>此次运行是否采用微信身份登录。</summary>
    private bool useWechatAccount;
    /// <summary>登录面板所属的 Unity 场景。</summary>
    private UnityScene loginScene;
    /// <summary>登录后持有的旅程场景句柄。</summary>
    private GameAssets.JourneyScene journeyScene;
    /// <summary>随登录 Prefab 内置的宿主模板，可在 YooAsset 初始化之前实例化。</summary>
    [SerializeField] private UiHost hostPrefab;
    /// <summary>当前登录画布的页面宿主，在叠加加载冒险场景时暂停。</summary>
    private UiHost ui;

    /// <summary>绑定登录控件并按平台选择账号输入或微信登录。</summary>
    private void Start()
    {
        ui = Instantiate(hostPrefab, transform.parent, false);
        ui.AttachScenePage((RectTransform)transform);
        loginBtn.onClick.AddListener(() => LoginAsync().Coroutine());
        useWechatAccount = LoginHelper.UsesWechatAccount;
        if (useWechatAccount)
        {
            accountLabel.gameObject.SetActive(false);
            account.gameObject.SetActive(false);
            loginLabel.text = "微信登录";
            feedback.text = "正在准备微信登录…";
        }
        else
        {
            account.onEndEdit.AddListener(_ =>
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) LoginAsync().Coroutine();
            });
        }
        StartCoroutine(RegisterWhenReady());
    }

    /// <summary>等主 Fiber 启动后将登录首屏注册为前台，微信模式在登记后自动登录。</summary>
    private IEnumerator RegisterWhenReady()
    {
        if (Init.Root == null) yield return new WaitUntil(() => Init.Root != null);
        RegisterLoginHost();
        if (useWechatAccount) LoginAsync().Coroutine();
    }

    /// <summary>把登录宿主接入所属主场景，兼容按钮点击早于等待协程恢复的同帧情况。</summary>
    private void RegisterLoginHost() => ui.AttachManager(Init.Root.GetComponent<UiManagerComponent>(), () => !loggingIn);

    /// <summary>先准备配置版本并建立登录会话，再取营地摘要准备首屏；完整角色存档按需读取。</summary>
    private async ETTask LoginAsync()
    {
        if (loggingIn) return;
        if (Init.Root == null)
        {
            ShowError("客户端正在初始化，请稍后重试。");
            return;
        }
        if (!useWechatAccount && string.IsNullOrWhiteSpace(account.text))
        {
            ShowError("请输入冒险账号。");
            account.ActivateInputField();
            return;
        }

        RegisterLoginHost();
        loggingIn = true;
        account.interactable = false;
        loginBtn.interactable = false;
        loginLabel.text = "连接中…";
        feedback.color = FeedbackColor;
        feedback.text = "正在连接服务器…";
        EntityRef<Scene> rootRef = Init.Root;
        bool assetsReady = false;
        bool openingJourney = false;
        bool journeyOpened = false;
        EntityRef<ClientSenderComponent> loginSession = default;
        try
        {
            // 将资源准备进度显示在登录面板。
            void ReportAssets(string status)
            {
                if (this != null) feedback.text = status;
            }

            await GameAssets.PrepareCatalogAsync(ReportAssets);
            if (this == null) return;
            assetsReady = true;
            feedback.text = useWechatAccount ? "正在使用微信账号登录…" : "正在连接服务器…";
            string loginAccount = useWechatAccount ? string.Empty : account.text.Trim();
            Scene root = rootRef;
            if (root == null) throw new RpcException(ErrorCore.ERR_Cancel, "登录场景已关闭。");
            var (playerId, sender) = await LoginHelper.Login(root, loginAccount, string.Empty);
            loginSession = sender;
            if (this == null) return;
            feedback.text = "正在读取冒险进度…";
            EntityRef<AdventureSession> progress = await AdventureClient.LoadProgressAsync(loginSession, ReportAssets);
            if (this == null) return;
            openingJourney = true;
            await AdventureScreen.PrepareCampEntryAsync(ReportAssets);
            if (this == null) return;
            feedback.text = "正在进入营地…";
            string playerName = useWechatAccount ? $"Capybara{playerId % 1_000_000_000:D9}" : loginAccount;
            await OpenJourney(progress, loginSession, playerName);
            journeyOpened = true;
            if (this != null) feedback.text = string.Empty;
        }
        catch (Exception error)
        {
            if (this != null)
            {
                if (error is RpcException rpcError && (rpcError.Error == ErrorCore.ERR_Cancel || (ClientSenderComponent)loginSession != null))
                    ShowError(rpcError.Message);
                else if (openingJourney) ShowError("无法打开旅程场景。请检查资源包后重试。");
                else if (!assetsReady) ShowError("资源准备失败。请检查资源包或网络后重试。");
                else if (error is RpcException rpc && rpc.Error == ErrorCode.ERR_WechatLogin) ShowError(rpc.Message);
                else ShowError("无法登录或读取进度。请确认服务端已启动，再试一次。");
            }
            Debug.LogException(error);
        }
        finally
        {
            if (!journeyOpened) ((ClientSenderComponent)loginSession)?.Dispose();
            if (this != null)
            {
                loggingIn = false;
                account.interactable = true;
                loginBtn.interactable = true;
                loginLabel.text = useWechatAccount ? "微信登录" : "进入营地";
            }
        }
    }

    /// <summary>叠加加载冒险场景，绑定当前登录会话；加载或绑定失败时恢复登录场景。</summary>
    /// <param name="progress">登录后独立载入的冒险会话，跨场景加载后重新解析。</param>
    /// <param name="loginSession">办理登录阶段请求的会话。</param>
    /// <param name="playerName">玩家名称。</param>
    private async Task OpenJourney(EntityRef<AdventureSession> progress,
        EntityRef<ClientSenderComponent> loginSession, string playerName)
    {
        loginScene = gameObject.scene;
        ui.SuspendScene();

        try
        {
            journeyScene = await GameAssets.LoadJourneySceneAsync();
            if (this == null || !loginScene.isLoaded || (ClientSenderComponent)loginSession == null)
                throw new RpcException(ErrorCore.ERR_Cancel, "登录会话已关闭，请重新登录。");

            SceneManager.SetActiveScene(journeyScene.Scene);
            var screen = journeyScene.Scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<AdventureScreen>())
                .FirstOrDefault(view => view != null);
            if (screen == null) throw new InvalidOperationException("Adventure scene has no AdventureScreen.");
            AdventureSession session = progress;
            if (session == null) throw new RpcException(ErrorCore.ERR_Cancel, "冒险会话已关闭。");
            screen.Bind(session, () => CloseJourney(loginSession).Coroutine(), playerName);
        }
        catch
        {
            await RestoreLoginScene();
            throw;
        }
    }

    /// <summary>退出冒险界面并清理对应场景。</summary>
    /// <param name="loginSession">办理登录阶段请求的会话。</param>
    private async ETTask CloseJourney(EntityRef<ClientSenderComponent> loginSession)
    {
        try
        {
            await RestoreLoginScene();
        }
        finally
        {
            ((ClientSenderComponent)loginSession)?.Dispose();
            if (this != null) ReturnToLogin();
        }
    }

    /// <summary>恢复登录时隐藏的场景对象。</summary>
    private async Task RestoreLoginScene()
    {
        try
        {
            if (journeyScene != null)
            {
                if (loginScene.isLoaded && SceneManager.GetActiveScene() == journeyScene.Scene)
                    SceneManager.SetActiveScene(loginScene);
                await journeyScene.UnloadAsync();
                UiPerformance.Memory("AdventureUnloaded");
            }
        }
        finally
        {
            journeyScene = null;
            if (ui != null) ui.ResumeScene();
        }
    }

    /// <summary>结束当前游戏界面并返回登录页。</summary>
    private void ReturnToLogin()
    {
        ResetFeedback();
        if (!useWechatAccount)
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(account.gameObject);
    }

    /// <summary>清除上一次登录提示。</summary>
    private void ResetFeedback()
    {
        feedback.color = FeedbackColor;
        feedback.text = useWechatAccount ? "使用同一微信账号可继续上次保存的冒险。" : "使用同一账号可继续上次保存的冒险。";
    }

    /// <summary>用错误样式显示当前操作失败的原因。</summary>
    /// <param name="text">要显示或格式化的文字。</param>
    private void ShowError(string text)
    {
        feedback.color = ErrorColor;
        feedback.text = text;
    }
}
