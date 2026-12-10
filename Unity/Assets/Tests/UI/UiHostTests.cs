#if UNITY_EDITOR
using System.Collections;
using CapybaraRebuild;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GameNetty.Tests
{
    /// <summary>在 PlayMode 使用正式 Prefab 验证页面、模态栈与撤退窗口绑定。</summary>
    public sealed class UiHostTests
    {
        /// <summary>每个测试单独实例化的宿主，结束后连同页面和遮罩释放。</summary>
        private UiHost host;

        /// <summary>登录切换测试的独立场景，隔离 Test Runner 自身的根对象。</summary>
        private Scene loginTestScene;

        /// <summary>实例化与冒险场景相同的宿主模板。</summary>
        [SetUp]
        public void SetUp() => host = Object.Instantiate(View("UiHost")).GetComponent<UiHost>();

        /// <summary>等待 Unity 在帧末回收测试创建的 UI。</summary>
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(host.gameObject);
            if (loginTestScene.IsValid() && loginTestScene.isLoaded)
                yield return SceneManager.UnloadSceneAsync(loginTestScene);
            yield return null;
        }

        /// <summary>按热更目录读取正式页面或窗口模板。</summary>
        /// <param name="name">Views 下的文件名，无扩展名。</param>
        private static RectTransform View(string name) =>
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/HotUpdate/UI/Views/" + name + ".prefab").GetComponent<RectTransform>();

        /// <summary>从正式登录 Prefab 启动，验证叠加场景前后复用原页，原本隐藏的对象继续隐藏。</summary>
        [UnityTest]
        public IEnumerator LoginResumesOriginalPage()
        {
            loginTestScene = SceneManager.CreateScene("UiLoginNavigationTest");
            var canvas = new GameObject("Login canvas", typeof(RectTransform), typeof(Canvas));
            SceneManager.MoveGameObjectToScene(canvas, loginTestScene);
            var hidden = new GameObject("Initially hidden");
            SceneManager.MoveGameObjectToScene(hidden, loginTestScene);
            hidden.SetActive(false);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/LoginPanel.prefab");
            var login = Object.Instantiate(prefab, canvas.transform, false);
            yield return null;
            var loginHost = login.GetComponentInParent<UiHost>();
            Assert.IsNotNull(loginHost);
            Assert.AreSame(login.transform, loginHost.Page);
            loginHost.SuspendScene();
            Assert.IsFalse(canvas.activeSelf);
            loginHost.ResumeScene();
            Assert.IsTrue(login.activeInHierarchy);
            Assert.IsFalse(hidden.activeSelf);
            Assert.AreSame(login.transform, loginHost.ActiveView);
        }

        /// <summary>检查多层返回、页面替换和恢复窗口的优先级，以及延迟销毁前的输入关闭。</summary>
        [UnityTest]
        public IEnumerator NavigationPreservesScopeAndInput()
        {
            var camp = host.ReplacePage(View("Camp"));
            var picker = host.OpenDialog(View("ChapterPicker"));
            RectTransform details = null;
            details = host.OpenDialog(View("ChapterMilestones"), back: () => host.CloseDialog(details));
            Assert.IsFalse(camp.GetComponentInParent<CanvasGroup>().interactable);
            Assert.IsFalse(picker.parent.GetComponent<CanvasGroup>().blocksRaycasts);
            Assert.IsTrue(details.parent.GetComponent<CanvasGroup>().interactable);
            host.RequestBack();
            Assert.AreSame(picker, host.ActiveView);
            Assert.IsFalse(details.gameObject.activeInHierarchy);
            Assert.IsTrue(picker.parent.GetComponent<CanvasGroup>().blocksRaycasts);

            var recoveryPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/HotUpdate/UI/Widgets/SaveRecovery.prefab");
            var recovery = host.OpenDialog(recoveryPrefab.GetComponent<RectTransform>(), UiDialogScope.Recovery);
            var sceneDialog = host.OpenDialog(View("DamageStatistics"), UiDialogScope.Scene);
            var next = host.ReplacePage(View("Journey"));
            host.RequestBack();
            Assert.AreSame(recovery, host.ActiveView);
            Assert.Less(sceneDialog.parent.GetSiblingIndex(), recovery.parent.GetSiblingIndex());
            Assert.IsFalse(picker.gameObject.activeInHierarchy);
            host.CloseDialog(picker);
            host.CloseDialog(recovery);
            Assert.AreSame(sceneDialog, host.ActiveView);
            host.CloseDialog(sceneDialog);
            Assert.AreSame(next, host.ActiveView);
            Assert.IsTrue(next.GetComponentInParent<CanvasGroup>().interactable);
            Assert.IsFalse(host.Feedback.GetComponent<CanvasGroup>().blocksRaycasts);
            yield return null;
            Assert.IsTrue(camp == null && picker == null && details == null);
        }

        /// <summary>验证路由栈保留父实例、快照刷新后重绑两层，切换页面后清空。</summary>
        [UnityTest]
        public IEnumerator RoutesSurviveRefreshAndLeaveWithPage()
        {
            host.ReplacePage(View("Camp"));
            RectTransform picker = null;
            host.Navigate(() => picker = host.OpenDialog(View("ChapterPicker"), back: host.PopRoute));
            host.PushRoute(() => host.OpenDialog(View("ChapterSweep"), back: host.PopRoute));
            var original = picker;
            host.RequestBack();
            Assert.AreSame(original, host.ActiveView);
            host.PushRoute(() => host.OpenDialog(View("ChapterMilestones"), back: host.PopRoute));
            host.ReplacePage(View("Camp"), preserveNavigation: true);
            host.RestoreNavigation();
            Assert.AreEqual("ChapterMilestones", host.ActiveView.name);
            Assert.AreNotSame(original, picker);
            host.RequestBack();
            Assert.AreSame(picker, host.ActiveView);
            var journey = host.ReplacePage(View("Journey"));
            host.RestoreNavigation();
            Assert.AreSame(journey, host.ActiveView);
            yield return null;
            Assert.IsTrue(original == null && picker == null);
        }

        /// <summary>验证详情路由可在页面重绘后恢复，失败的导航不会清掉原路径。</summary>
        [Test]
        public void RoutesSurviveRedraw()
        {
            var camp = View("Camp");
            host.ReplacePage(camp);
            int bindings = 0;
            RectTransform picker = null;
            host.Navigate(() => { bindings++; picker = host.OpenDialog(View("ChapterPicker"), back: host.PopRoute); });
            host.PushRoute(() => host.OpenDialog(View("ChapterMilestones"), back: host.PopRoute));
            host.RequestBack();
            Assert.AreSame(picker, host.ActiveView);
            Assert.Throws<System.InvalidOperationException>(() => host.Navigate(() =>
            {
                host.OpenDialog(View("ChapterSweep"));
                throw new System.InvalidOperationException("模拟绑定失败");
            }));
            Assert.AreSame(picker, host.ActiveView);
            var oldPicker = picker;
            host.ReplacePage(camp, preserveNavigation: true);
            host.RestoreNavigation();
            host.RestoreNavigation();
            Assert.AreEqual(2, bindings);
            Assert.AreNotSame(oldPicker, picker);
            Assert.AreSame(picker, host.ActiveView);
            host.RequestBack();
            Assert.AreSame(host.Page, host.ActiveView);
        }

        /// <summary>验证序列化按钮引用和绑定替换，确保一次点击只执行当前业务动作。</summary>
        [Test]
        public void RetreatUsesCurrentBindings()
        {
            host.ReplacePage(View("Journey"));
            var window = host.OpenDialog(View("Retreat"));
            var view = window.GetComponent<RetreatDialogView>();
            int calls = 0;
            view.Bind(() => calls += 100, null, null, () => calls += 100);
            view.Bind(() => calls++, () => calls += 2, () => calls += 4, null);
            Assert.IsFalse(window.Find("Content/GM").gameObject.activeSelf);
            foreach (string button in new[] { "Resume", "Retreat", "Back to login" })
                window.Find("Content/" + button).GetComponent<Button>().onClick.Invoke();
            Assert.AreEqual(7, calls);
        }
    }
}
#endif
