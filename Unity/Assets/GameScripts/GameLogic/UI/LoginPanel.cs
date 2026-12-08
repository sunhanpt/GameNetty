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
    public InputField account;
    public Button loginBtn;
    
    [SerializeField] private Text feedback;
    [SerializeField] private Text accountLabel;
    [SerializeField] private Text loginLabel;
    private static readonly Color FeedbackColor = new Color32(174, 200, 183, 255);
    private static readonly Color ErrorColor = new Color32(246, 159, 148, 255);
    private bool loggingIn;
    private bool useWechatAccount;
    private UnityScene loginScene;
    private GameAssets.JourneyScene journeyScene;
    private GameObject[] hiddenRoots = Array.Empty<GameObject>();

    private void Start()
    {
        loginBtn.onClick.AddListener(() => LoginAsync().Coroutine());
        useWechatAccount = LoginHelper.UsesWechatAccount;
        if (useWechatAccount)
        {
            accountLabel.gameObject.SetActive(false);
            account.gameObject.SetActive(false);
            loginLabel.text = "微信登录";
            feedback.text = "正在准备微信登录…";
            StartCoroutine(LoginWithWechatOnStart());
            return;
        }

        account.onEndEdit.AddListener(_ =>
        {
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) LoginAsync().Coroutine();
        });
    }

    private IEnumerator LoginWithWechatOnStart()
    {
        yield return new WaitUntil(() => Init.Root != null);
        LoginAsync().Coroutine();
    }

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

        loggingIn = true;
        account.interactable = false;
        loginBtn.interactable = false;
        loginLabel.text = "连接中…";
        feedback.color = FeedbackColor;
        feedback.text = "正在连接服务器…";
        Scene root = Init.Root;
        bool assetsReady = false;
        bool openingJourney = false;
        bool journeyOpened = false;
        EntityRef<ClientSenderComponent> loginSession = default;
        try
        {
            void ReportAssets(string status)
            {
                if (this != null) feedback.text = status;
            }

            await GameAssets.PrepareCatalogAsync(ReportAssets);
            if (this == null) return;
            assetsReady = true;
            feedback.text = useWechatAccount ? "正在使用微信账号登录…" : "正在连接服务器…";
            string loginAccount = useWechatAccount ? string.Empty : account.text.Trim();
            var (playerId, sender) = await LoginHelper.Login(root, loginAccount, string.Empty);
            loginSession = sender;
            if (this == null) return;
            feedback.text = "正在读取冒险进度…";
            var catalog = AdventureCatalog.Load();
            var overview = await AdventureClient.ReadCampOverviewAsync(loginSession, catalog.Version);
            if (this == null) return;
            openingJourney = true;
            var camp = await AdventureScreen.PrepareCampEntryAsync(catalog, overview.View, ReportAssets);
            if (this == null) return;
            feedback.text = "正在进入营地…";
            string playerName = useWechatAccount ? $"Capybara{playerId % 1_000_000_000:D9}" : loginAccount;
            await OpenJourney(catalog, camp, overview, loginSession, playerName);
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
    private async Task OpenJourney(AdventureCatalog catalog, Adventure camp, (CampOverviewData View, long Revision) overview,
        EntityRef<ClientSenderComponent> loginSession, string playerName)
    {
        loginScene = gameObject.scene;
        hiddenRoots = loginScene.GetRootGameObjects().Where(root => root.activeSelf).ToArray();
        foreach (var root in hiddenRoots) root.SetActive(false);

        try
        {
            journeyScene = await GameAssets.LoadJourneySceneAsync();
            if (this == null || !loginScene.isLoaded || (ClientSenderComponent)loginSession == null)
                throw new RpcException(ErrorCore.ERR_Cancel, "登录会话已关闭，请重新登录。");

            SceneManager.SetActiveScene(journeyScene.Scene);
            var screen = journeyScene.Scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<AdventureScreen>())
                .FirstOrDefault(view => view != null);
            if (screen == null) throw new InvalidOperationException("Adventure scene has no AdventureScreen.");
            screen.Bind(catalog, camp, overview.View, overview.Revision,
                () => AdventureClient.ReadCampProfileAsync(loginSession, catalog.Version),
                (command, revision, commandId) => AdventureClient.SendForViewAsync(loginSession, catalog.Version, command, revision, commandId),
                () => CloseJourney(loginSession).Coroutine(), playerName);
        }
        catch
        {
            await RestoreLoginScene();
            throw;
        }
    }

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

    private async Task RestoreLoginScene()
    {
        try
        {
            if (journeyScene != null)
            {
                if (loginScene.isLoaded && SceneManager.GetActiveScene() == journeyScene.Scene)
                    SceneManager.SetActiveScene(loginScene);
                await journeyScene.UnloadAsync();
            }
        }
        finally
        {
            journeyScene = null;
            foreach (var root in hiddenRoots)
                if (root != null) root.SetActive(true);
            hiddenRoots = Array.Empty<GameObject>();
        }
    }

    private void ReturnToLogin()
    {
        gameObject.SetActive(true);
        ResetFeedback();
        if (!useWechatAccount)
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(account.gameObject);
    }

    private void ResetFeedback()
    {
        feedback.color = FeedbackColor;
        feedback.text = useWechatAccount ? "使用同一微信账号可继续上次保存的冒险。" : "使用同一账号可继续上次保存的冒险。";
    }

    private void ShowError(string text)
    {
        feedback.color = ErrorColor;
        feedback.text = text;
    }
}
