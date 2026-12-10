using System;
using UnityEngine;
using UnityEngine.UI;

namespace CapybaraRebuild
{
    /// <summary>撤退确认窗口的视图。Prefab 提供按钮引用，冒险表现层绑定恢复、撤退和退出动作。</summary>
    public sealed class RetreatDialogView : MonoBehaviour
    {
        /// <summary>关闭窗口并继续冒险的按钮。</summary>
        [SerializeField] private Button resumeButton;
        /// <summary>请求放弃旅程的按钮。</summary>
        [SerializeField] private Button retreatButton;
        /// <summary>返回账号登录场景的按钮。</summary>
        [SerializeField] private Button loginButton;
        /// <summary>仅在绑定调试操作时显示的入口。</summary>
        [SerializeField] private Button gmButton;
        /// <summary>依次为继续旅程、确认撤退、返回登录、打开调试窗口的回调，随实例释放。</summary>
        private Action resume, retreat, login, gm;

        /// <summary>每个实例只注册一组按钮监听，重复绑定时读取最新业务回调。</summary>
        private void Awake()
        {
            resumeButton.onClick.AddListener(() => resume?.Invoke());
            retreatButton.onClick.AddListener(() => retreat?.Invoke());
            loginButton.onClick.AddListener(() => login?.Invoke());
            gmButton.onClick.AddListener(() => gm?.Invoke());
        }

        /// <summary>绑定窗口的业务意图，控制开发入口的可见性。</summary>
        /// <param name="onResume">恢复旅程并关闭此窗口。</param>
        /// <param name="onRetreat">由冒险会话执行撤退命令。</param>
        /// <param name="onLogin">退出当前场景和登录会话。</param>
        /// <param name="onGm">打开调试入口，正式版本传入空值。</param>
        public void Bind(Action onResume, Action onRetreat, Action onLogin, Action onGm)
        {
            resume = onResume;
            retreat = onRetreat;
            login = onLogin;
            gm = onGm;
            gmButton.gameObject.SetActive(gm != null);
        }
    }
}
