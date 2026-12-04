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

public class LoginPanel : MonoBehaviour
{
    public InputField account;
    public Button loginBtn;
    
    [SerializeField] private Text feedback;
    [SerializeField] private Text accountLabel;
    [SerializeField] private Text loginLabel;
    [SerializeField] private Button demoButton;
    private bool loggingIn;
    private bool useWechatAccount;
    private UnityScene loginScene;
    private GameAssets.JourneyScene journeyScene;
    private GameObject[] hiddenRoots = Array.Empty<GameObject>();

    private void Start()
    {
        loginBtn.onClick.AddListener(() => LoginAsync(false).Coroutine());
        demoButton.onClick.AddListener(() => LoginAsync(true).Coroutine());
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
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) LoginAsync(false).Coroutine();
        });
    }

    private IEnumerator LoginWithWechatOnStart()
    {
        yield return new WaitUntil(() => Init.Root != null);
        LoginAsync(false).Coroutine();
    }

    private async ETTask LoginAsync(bool frameworkDemo)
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
        demoButton.interactable = false;
        loginLabel.text = "连接中…";
        feedback.color = AdventureUi.Muted;
        feedback.text = "正在连接服务器…";
        Scene root = Init.Root;
        bool assetsReady = false;
        bool openingJourney = false;
        try
        {
            void ReportAssets(string status)
            {
                if (this != null) feedback.text = status;
            }

            if (frameworkDemo) await GameAssets.PrepareDemoAsync(ReportAssets);
            else await GameAssets.PrepareCatalogAsync(ReportAssets);
            if (this == null) return;
            assetsReady = true;
            feedback.text = useWechatAccount ? "正在使用微信账号登录…" : "正在连接服务器…";
            await LoginHelper.Login(root, useWechatAccount ? string.Empty : account.text.Trim(), string.Empty);
            if (this == null) return;
            feedback.text = "正在读取冒险进度…";
            ClientSenderComponent sender = root.GetComponent<ClientSenderComponent>();
            if (frameworkDemo)
            {
                C2G_Adventure request = C2G_Adventure.Create();
                G2C_Adventure snapshot = await sender.Call(request, false) as G2C_Adventure;
                if (snapshot == null || snapshot.Error != 0 || snapshot.PlayerId == 0)
                    throw new InvalidOperationException(snapshot?.Message ?? "无法读取冒险快照。");
                if (this == null) return;
                AdventurePanel.Open(transform.parent, feedback.font, sender, snapshot, ReturnToLogin);
                gameObject.SetActive(false);
            }
            else
            {
                var catalog = AdventureCatalog.Load();
                Task<AdventureReply> Send(AdventureCommand command, long revision, string commandId) =>
                    SendAdventure(sender, catalog.Version, command, revision, commandId);
                var snapshot = await Send(new AdventureCommand(JourneyAction.Snapshot), 0, null);
                if (snapshot.Error != 0)
                {
                    root.RemoveComponent<ClientSenderComponent>();
                    ShowError(snapshot.Message);
                    return;
                }
                if (this == null) return;
                openingJourney = true;
                Adventure preparedGame = await AdventureScreen.PrepareSnapshotAsync(catalog, snapshot, ReportAssets);
                if (this == null) return;
                feedback.text = "正在进入旅程场景…";
                await OpenJourney(catalog, preparedGame, snapshot.Revision, Send);
            }
            feedback.text = string.Empty;
        }
        catch (Exception error)
        {
            if (assetsReady) root.RemoveComponent<ClientSenderComponent>();
            if (this != null)
            {
                if (openingJourney) ShowError("无法打开旅程场景。请检查资源包后重试。");
                else if (!assetsReady) ShowError("资源准备失败。请检查资源包或网络后重试。");
                else if (error is RpcException rpc && rpc.Error == ErrorCode.ERR_WechatLogin) ShowError(rpc.Message);
                else ShowError("无法登录或读取进度。请确认服务端已启动，再试一次。");
            }
            Debug.LogException(error);
        }
        finally
        {
            if (this != null)
            {
                loggingIn = false;
                account.interactable = true;
                loginBtn.interactable = true;
                demoButton.interactable = true;
                loginLabel.text = useWechatAccount ? "微信登录" : "进入营地";
            }
        }
    }

    private static async Task<AdventureReply> SendAdventure(ClientSenderComponent sender, string catalogVersion,
        AdventureCommand command, long revision, string commandId)
    {
        if (sender.IsDisposed) throw new InvalidOperationException("登录会话已关闭。");
        using C2G_CapybaraAdventure request = C2G_CapybaraAdventure.Create();
        request.CatalogVersion = catalogVersion;
        request.CommandId = commandId;
        request.ExpectedRevision = revision;
        request.Action = (int)command.Action;
        request.Id = command.Id;
        request.Option = command.Option;
        request.Currency = command.Currency;
        request.Cost = command.Cost;
        request.Draws = command.Draws;
        using G2C_CapybaraAdventure response = await sender.Call(request, false) as G2C_CapybaraAdventure;
        if (response == null) throw new InvalidOperationException("服务器未返回旅程快照。");
        return new AdventureReply(response.Error, response.Message, response.Revision, response.GameDayTicks,
            response.StateJson, response.ResultJson);
    }

    private async Task OpenJourney(AdventureCatalog catalog, Adventure preparedGame, long snapshotRevision,
        Func<AdventureCommand, long, string, Task<AdventureReply>> send)
    {
        loginScene = gameObject.scene;
        hiddenRoots = loginScene.GetRootGameObjects().Where(root => root.activeSelf).ToArray();
        foreach (var root in hiddenRoots) root.SetActive(false);

        try
        {
            journeyScene = await GameAssets.LoadJourneySceneAsync();
            SceneManager.SetActiveScene(journeyScene.Scene);
            var screen = journeyScene.Scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<AdventureScreen>())
                .FirstOrDefault(view => view != null);
            if (screen == null) throw new InvalidOperationException("Adventure scene has no AdventureScreen.");
            screen.Bind(catalog, preparedGame, snapshotRevision, send, () => CloseJourney().Coroutine());
        }
        catch
        {
            await RestoreLoginScene();
            throw;
        }
    }

    private async ETTask CloseJourney()
    {
        try
        {
            await RestoreLoginScene();
        }
        finally
        {
            ReturnToLogin();
        }
    }

    private async Task RestoreLoginScene()
    {
        SceneManager.SetActiveScene(loginScene);
        try
        {
            if (journeyScene != null) await journeyScene.UnloadAsync();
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
        Init.Root?.RemoveComponent<ClientSenderComponent>();
        gameObject.SetActive(true);
        ResetFeedback();
        if (!useWechatAccount)
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(account.gameObject);
    }

    private void ResetFeedback()
    {
        feedback.color = AdventureUi.Muted;
        feedback.text = useWechatAccount ? "使用同一微信账号可继续上次保存的冒险。" : "使用同一账号可继续上次保存的冒险。";
    }

    private void ShowError(string text)
    {
        feedback.color = AdventureUi.Warning;
        feedback.text = text;
    }
}
