using System;
using System.Linq;
using ET;
using UnityEngine;

namespace CapybaraRebuild
{
    public sealed partial class UiHost
    {
        /// <summary>所属主 Fiber 管理器的生命周期引用，根场景销毁后自动失效。</summary>
        private EntityRef<UiManagerComponent> manager;
        /// <summary>判断当前业务是否允许返回；空值表示交给顶层窗口决定。</summary>
        private Func<bool> allowBack;
        /// <summary>宿主是否已接入中央返回分派，用于兼容单独预览的场景。</summary>
        internal bool IsManaged => (UiManagerComponent)manager != null;

        /// <summary>首屏可用后向所属根场景注册。同一管理器内重复调用不会改变前后台顺序。</summary>
        /// <param name="owner">本次会话所属的主场景 UI 管理器。</param>
        /// <param name="canGoBack">收到返回动作时检查业务是否空闲，空值表示允许。</param>
        public void AttachManager(UiManagerComponent owner, Func<bool> canGoBack = null)
        {
            if (owner == null || owner.IsDisposed) throw new ArgumentException("UI 管理器尚未就绪。", nameof(owner));
            if (Page == null) throw new InvalidOperationException("请先绑定宿主的首屏。");
            if ((UiManagerComponent)manager != owner)
            {
                DetachManager();
                owner.Register(this);
                manager = owner;
            }
            allowBack = canGoBack;
        }

        /// <summary>退出业务时立即撤销宿主，重复调用或主场景已销毁时同样安全。</summary>
        public void DetachManager()
        {
            ((UiManagerComponent)manager)?.Unregister(this);
            manager = default;
            allowBack = null;
        }

        /// <summary>处理场景卸载或外部销毁，清理仍属于本实例的登记。</summary>
        private void OnDestroy() => DetachManager();

        /// <summary>叠加场景期间由本宿主停用的根对象，仅恢复原本启用的对象。</summary>
        private GameObject[] suspendedRoots;

        /// <summary>接管启动场景已加载的 Prefab 实例，保留序列化引用与监听。</summary>
        /// <param name="instance">与宿主同场景的首屏实例，挂入宿主后由宿主管理生命周期。</param>
        public void AttachScenePage(RectTransform instance)
        {
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            if (Page != null || instance.gameObject.scene != gameObject.scene)
                throw new InvalidOperationException("首屏必须属于当前场景且宿主尚无页面。");
            instance.SetParent(pages.transform, false);
            Page = instance;
            UpdateInput();
        }

        /// <summary>叠加加载下一场景前暂停当前画布、相机和输入系统。</summary>
        public void SuspendScene()
        {
            if (suspendedRoots != null) return;
            suspendedRoots = gameObject.scene.GetRootGameObjects().Where(root => root.activeSelf).ToArray();
            foreach (var root in suspendedRoots) root.SetActive(false);
        }

        /// <summary>在加载失败或退出上层场景时恢复原画布及页面实例。</summary>
        public void ResumeScene()
        {
            var roots = suspendedRoots;
            if (roots == null) return;
            suspendedRoots = null;
            foreach (var root in roots)
                if (root != null) root.SetActive(true);
        }
    }
}
