using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CapybaraRebuild
{
    /// <summary>窗口随页面重绘、随场景退出或在系统恢复操作结束时关闭，后两类依次覆盖前一类。</summary>
    public enum UiDialogScope { Page, Scene, Recovery }

    /// <summary>单个 Canvas 内的 uGUI 宿主。调用者提供已加载的 Prefab，宿主管理实例、显示顺序与输入。</summary>
    [DisallowMultipleComponent]
    public sealed partial class UiHost : MonoBehaviour
    {
        /// <summary>承载唯一主页面的节点，打开弹窗时暂停页面交互。</summary>
        [SerializeField] private CanvasGroup pages;
        /// <summary>弹窗按作用域和打开顺序排列的容器。</summary>
        [SerializeField] private RectTransform dialogs;
        /// <summary>仅显示提示和表现，Prefab 已关闭射线命中。</summary>
        [SerializeField] private RectTransform feedback;
        /// <summary>全屏透明输入遮罩及 CanvasGroup 模板，保存在宿主 Prefab 中并默认隐藏。</summary>
        [SerializeField] private CanvasGroup frameTemplate;
        /// <summary>底层到顶层的已打开窗口，每个窗口只归当前宿主管理。</summary>
        private readonly List<Dialog> stack = new();
        /// <summary>当前页面实例，替换时与该页弹窗一起退场。</summary>
        public RectTransform Page { get; private set; }
        /// <summary>当前接收交互的页面或窗口，异步加载结束时可据此核对发起者。</summary>
        public RectTransform ActiveView => stack.Count == 0 ? Page : stack[stack.Count - 1].View;
        /// <summary>非交互提示及特效的挂点，随宿主销毁。</summary>
        public RectTransform Feedback => feedback;

        /// <summary>前台窗口切换的版本，防止异步返回后误投递到重新露出的同一实例。</summary>
        internal long NavigationVersion { get; private set; }
        /// <summary>上次输入分派的目标，用于检测前台变化。</summary>
        private RectTransform previousActive;

        /// <summary>记录一个弹窗的内容、输入遮罩、关闭策略与可恢复的键盘焦点。</summary>
        private sealed class Dialog
        {
            /// <summary>业务绑定和精确关闭使用的实例。</summary>
            internal RectTransform View;
            /// <summary>随内容一起释放的模态外框。</summary>
            internal CanvasGroup Frame;
            /// <summary>窗口的存活范围和层级优先级。</summary>
            internal UiDialogScope Scope;
            /// <summary>顶层窗口收到返回操作时执行，空值表示需在界面内完成操作。</summary>
            internal Action Back;
            /// <summary>创建该实例的逻辑路由，临时窗口为空。</summary>
            internal Route Owner;
            /// <summary>窗口覆盖前的选中对象，关闭时仅在仍可交互的层级中恢复。</summary>
            internal GameObject PreviousSelection;
        }

        /// <summary>在页面、窗口或提示层内加载嵌入视图；父实例退场时 Unity 同时释放子视图。</summary>
        /// <param name="prefab">已准备好的内容预制体。</param>
        /// <param name="parent">属于本宿主的挂点，决定绘制顺序和回收时机。</param>
        public RectTransform MountContent(RectTransform prefab, RectTransform parent)
        {
            if (parent == null || !parent.IsChildOf(transform))
                throw new ArgumentException("内容挂点必须属于当前界面宿主。", nameof(parent));
            var instance = Instantiate(prefab, parent, false);
            instance.name = prefab.name;
            return instance;
        }

        /// <summary>显示限时提示，由父页面或计时器中先结束的一方回收实例。</summary>
        /// <param name="prefab">提示层的预制体。</param>
        /// <param name="parent">持有提示的页面或反馈层。</param>
        /// <param name="seconds">提示显示的游戏时间，单位为秒。</param>
        public RectTransform ShowNotice(RectTransform prefab, RectTransform parent, float seconds)
        {
            var view = MountContent(prefab, parent);
            Destroy(view.gameObject, seconds);
            return view;
        }

        /// <summary>提前结束子视图或反馈，停用后在帧末释放。</summary>
        /// <param name="instance">由本宿主挂载的内容实例，已经释放或为空时忽略。</param>
        public void DismissContent(RectTransform instance)
        {
            if (instance != null && instance.IsChildOf(transform))
                Retire(instance.gameObject);
        }

        /// <summary>实例化新页面，清理旧页面及其弹窗，保留独立的场景窗口。</summary>
        /// <param name="prefab">资源系统已准备好的页面预制体。</param>
        /// <param name="preserveNavigation">同一主页面按新数据重绘时保留路由，切换业务页面时清空。</param>
        public RectTransform ReplacePage(RectTransform prefab, bool preserveNavigation = false)
        {
            var next = Instantiate(prefab, pages.transform, false);
            next.name = prefab.name;
            if (!preserveNavigation) routes.Clear();
            for (int i = stack.Count - 1; i >= 0; --i)
                if (stack[i].Scope == UiDialogScope.Page) RemoveAt(i);
            if (Page != null) Retire(Page.gameObject);
            Page = next;
            UpdateInput();
            return next;
        }

        /// <summary>打开弹窗并返回本次实例。同范围的窗口按打开顺序叠放，恢复窗口优先接收输入。</summary>
        /// <param name="prefab">已准备好的弹窗内容预制体。</param>
        /// <param name="scope">决定页面重绘时是否关闭及输入优先级。</param>
        /// <param name="back">顶层收到返回时执行的业务关闭动作；空值表示必须使用窗口按钮。</param>
        public RectTransform OpenDialog(RectTransform prefab, UiDialogScope scope = UiDialogScope.Page, Action back = null)
        {
            if (prefab == null) throw new ArgumentNullException(nameof(prefab));
            var frame = Instantiate(frameTemplate, dialogs, false);
            var view = Instantiate(prefab, frame.transform, false);
            view.name = prefab.name;
            frame.name = prefab.name + " Frame";
            int index = stack.FindIndex(entry => entry.Scope > scope);
            var dialog = new Dialog { View = view, Frame = frame, Scope = scope, Back = back, Owner = scope == UiDialogScope.Page ? binding : null,
                PreviousSelection = EventSystem.current?.currentSelectedGameObject };
            if (index < 0) stack.Add(dialog);
            else
            {
                frame.transform.SetSiblingIndex(stack[index].Frame.transform.GetSiblingIndex());
                stack.Insert(index, dialog);
            }
            frame.gameObject.SetActive(true);
            UpdateInput();
            return view;
        }

        /// <summary>关闭指定实例。重复关闭已退场的窗口不会影响后来打开的窗口。</summary>
        /// <param name="view">OpenDialog 返回的实例根节点。</param>
        public void CloseDialog(RectTransform view)
        {
            if (view == null) return;
            int index = stack.FindIndex(entry => entry.View == view);
            if (index < 0) return;
            var previous = index == stack.Count - 1 ? stack[index].PreviousSelection : null;
            RemoveAt(index);
            UpdateInput();
            if (previous != null && previous.activeInHierarchy && InActiveLayer(previous))
                EventSystem.current?.SetSelectedGameObject(previous);
        }

        /// <summary>把返回操作交给顶层窗口；顶层要求显式确认时不会向下传递。</summary>
        public void RequestBack()
        {
            if (stack.Count > 0 && (allowBack == null || allowBack())) stack[stack.Count - 1].Back?.Invoke();
        }

        /// <summary>解除窗口登记并一起回收内容和输入遮罩。</summary>
        /// <param name="index">窗口在本宿主栈中的下标。</param>
        private void RemoveAt(int index)
        {
            var frame = stack[index].Frame;
            stack.RemoveAt(index);
            Retire(frame.gameObject);
        }

        /// <summary>立即停用旧节点，防止 Unity 在帧末销毁前继续接收点击。</summary>
        /// <param name="instance">本宿主拥有的页面或模态外框实例。</param>
        private static void Retire(GameObject instance)
        {
            instance.SetActive(false);
            Destroy(instance);
        }

        /// <summary>检查焦点对象是否属于当前可交互的页面或模态外框。</summary>
        /// <param name="target">EventSystem 记录的选中对象。</param>
        private bool InActiveLayer(GameObject target)
        {
            var root = stack.Count == 0 ? pages.transform : stack[stack.Count - 1].Frame.transform;
            return target.transform.IsChildOf(root);
        }

        /// <summary>只允许最上层接收指针与导航输入，并清除宿主内已被遮挡的焦点。</summary>
        private void UpdateInput()
        {
            if (!ReferenceEquals(previousActive, ActiveView))
            {
                previousActive = ActiveView;
                NavigationVersion++;
            }
            pages.interactable = pages.blocksRaycasts = stack.Count == 0;
            for (int i = 0; i < stack.Count; ++i)
                stack[i].Frame.interactable = stack[i].Frame.blocksRaycasts = i == stack.Count - 1;
            var events = EventSystem.current;
            var selected = events?.currentSelectedGameObject;
            if (selected != null && selected.transform.IsChildOf(transform) &&
                (!selected.activeInHierarchy || !InActiveLayer(selected))) events.SetSelectedGameObject(null);
        }
    }
}
