using System.Collections.Generic;
using CapybaraRebuild;

namespace ET
{
    /// <summary>客户端主 Fiber 的跨场景 UI 入口。按前台顺序记录已完成绑定的场景宿主。</summary>
    [ComponentOf(typeof(Scene))]
    public sealed class UiManagerComponent : Entity, IAwake, IDestroy
    {
        /// <summary>按注册顺序保存宿主，后注册的可用宿主优先；场景卸载或组件销毁时解除引用。</summary>
        internal readonly List<UiHost> Hosts = new();
    }

    /// <summary>供主线程上的场景和 ET 表现处理器登记宿主、查找前台 UI 并分派返回操作。</summary>
    [FriendOf(typeof(UiManagerComponent))]
    [EntitySystemOf(typeof(UiManagerComponent))]
    public static partial class UiManagerComponentSystem
    {
        /// <summary>根场景退出时解除所有 Unity 对象引用，组件回收后可重新使用。</summary>
        [EntitySystem]
        private static void Destroy(this UiManagerComponent self) => self.Hosts.Clear();

        /// <summary>把完成首屏绑定的宿主加入前台顺序；同一实例重复登记保持原次序。</summary>
        /// <param name="host">在主线程上完成页面绑定的场景宿主。</param>
        internal static void Register(this UiManagerComponent self, UiHost host)
        {
            if (!self.Hosts.Contains(host)) self.Hosts.Add(host);
        }

        /// <summary>按实例注销，旧场景退场不会清除后来登记的宿主。</summary>
        /// <param name="host">退场的确切宿主实例。</param>
        internal static void Unregister(this UiManagerComponent self, UiHost host) => self.Hosts.Remove(host);

        /// <summary>从前到后查找已准备好页面且处于启用状态的宿主。切换空档返回 false。</summary>
        /// <param name="host">本次调用可使用的宿主，无可用宿主时为空。跨 await 后应重新查询。</param>
        public static bool TryGetActiveHost(this UiManagerComponent self, out UiHost host)
        {
            for (int i = self.Hosts.Count - 1; i >= 0; --i)
            {
                var candidate = self.Hosts[i];
                if (candidate != null && candidate.isActiveAndEnabled && candidate.Page != null)
                {
                    host = candidate;
                    return true;
                }
            }
            host = null;
            return false;
        }

        /// <summary>将一次返回操作只交给当前宿主，由窗口及当前业务决定是否响应。</summary>
        public static void RequestBack(this UiManagerComponent self)
        {
            if (self.TryGetActiveHost(out var host)) host.RequestBack();
        }
    }
}
