using System;
using System.Collections.Generic;
using UnityEngine.UI;

namespace CapybaraRebuild
{
    public sealed partial class UiHost
    {
        /// <summary>记录可重绘的详情入口，窗口实例随页面刷新而更换。</summary>
        private sealed class Route
        {
            /// <summary>从最新快照绑定界面的操作，只应捕获稳定业务参数。</summary>
            internal Action Draw;
            /// <summary>该路由的主列表位置，重绑时沿用，弹出路由后释放。</summary>
            internal readonly ScrollBookmark Scroll = new();
        }

        /// <summary>保存一个页面或路由的主滚动列表与刷新前的位置。</summary>
        private sealed class ScrollBookmark
        {
            /// <summary>当前绑定的列表，旧实例退场时清空。</summary>
            internal ScrollRect List;
            /// <summary>垂直归一化位置，1 表示列表顶部。</summary>
            internal float Position = 1;
        }

        /// <summary>主页面的滚动记录，详情弹窗拥有各自的记录。</summary>
        private readonly ScrollBookmark pageScroll = new();

        /// <summary>页面重绘之前分别记录主页面和打开的详情列表。</summary>
        /// <param name="preserve">保留当前位置时为真；重置时从顶部开始。</param>
        public void CaptureScroll(bool preserve)
        {
            // 已关闭的临时列表可能在帧末被销毁，仅读取仍有效的控件。
            void Capture(ScrollBookmark bookmark)
            {
                bookmark.Position = preserve && bookmark.List != null ? bookmark.List.verticalNormalizedPosition : 1;
                bookmark.List = null;
            }
            Capture(pageScroll);
            foreach (var route in routes) Capture(route.Scroll);
        }

        /// <summary>登记绑定中的主列表，返回布局完成后应恢复的归一化位置。</summary>
        /// <param name="list">新实例的滚动控件；一次性弹窗独立从顶部开始。</param>
        public float TrackScroll(ScrollRect list)
        {
            if (binding == null && (Page == null || !list.transform.IsChildOf(Page))) return 1;
            var bookmark = binding?.Scroll ?? pageScroll;
            bookmark.List = list;
            return bookmark.Position;
        }

        /// <summary>从父页到详情页的路径，独立于帧末销毁的窗口实例。</summary>
        private readonly List<Route> routes = new();
        /// <summary>当前绘制的路由，仅在同步绑定期间用于标记新窗口。</summary>
        private Route binding;

        /// <summary>替换当前页面的详情路径。</summary>
        /// <param name="draw">新窗口绑定入口，空值表示回到主页面。</param>
        public void Navigate(Action draw)
        {
            if (draw == null)
            {
                ClearNavigation();
                return;
            }
            // 新入口绑定成功后再释放旧路径；资源或控件绑定失败时原窗口仍能操作。
            int previousCount = routes.Count;
            PushRoute(draw);
            for (int i = previousCount - 1; i >= 0; --i) RemoveRouteAt(i);
        }

        /// <summary>在保留下层实例、监听及滚动位置的同时打开一层详情。</summary>
        /// <param name="draw">新增窗口的绑定入口，页面重绘时会再次调用。</param>
        public void PushRoute(Action draw)
        {
            if (draw == null) throw new ArgumentNullException(nameof(draw));
            int first = routes.Count;
            var route = new Route { Draw = draw };
            routes.Add(route);
            try { BindRoute(route); }
            catch
            {
                while (routes.Count > first) PopRoute();
                throw;
            }
        }

        /// <summary>关闭当前路由创建的窗口，并恢复父层输入。</summary>
        public void PopRoute()
        {
            if (routes.Count == 0) return;
            RemoveRouteAt(routes.Count - 1);
        }

        /// <summary>解除一项路由及其创建的窗口，保留其他路由拥有的窗口实例。</summary>
        /// <param name="index">当前路径中的路由下标。</param>
        private void RemoveRouteAt(int index)
        {
            var route = routes[index];
            routes.RemoveAt(index);
            for (int i = stack.Count - 1; i >= 0; --i)
                if (stack[i].Owner == route) CloseDialog(stack[i].View);
        }

        /// <summary>离开页签或退出营地时清理整条导航路径。</summary>
        public void ClearNavigation()
        {
            while (routes.Count > 0) PopRoute();
        }

        /// <summary>主页面刷新后按原顺序绑定仍有效的逻辑路由，旧实例由 ReplacePage 回收。</summary>
        public void RestoreNavigation()
        {
            for (int i = 0; i < routes.Count; ++i)
            {
                var route = routes[i];
                if (stack.Exists(dialog => dialog.Owner == route)) continue;
                try { BindRoute(route); }
                catch
                {
                    // 上层详情依赖当前路由，绑定失败后一起撤回，露出已成功恢复的窗口。
                    while (routes.Count > i) PopRoute();
                    throw;
                }
            }
        }

        /// <summary>把同步绘制期间打开的窗口关联到本次路由。</summary>
        /// <param name="route">需要绑定的导航记录。</param>
        private void BindRoute(Route route)
        {
            var previous = binding;
            binding = route;
            try { route.Draw(); }
            finally { binding = previous; }
        }
    }
}
