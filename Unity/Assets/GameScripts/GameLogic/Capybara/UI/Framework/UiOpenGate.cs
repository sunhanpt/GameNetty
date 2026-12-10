using System;
using System.Threading.Tasks;

namespace CapybaraRebuild
{
    /// <summary>区分成功显示、并发拦截、来源失效以及失败发生在哪个阶段。</summary>
    internal enum UiOpenResult { Opened, Busy, Obsolete, LoadFailed, BindFailed }

    /// <summary>单个场景持有的异步开窗入口，在等待资源和绑定期间独占一次请求。</summary>
    internal sealed class UiOpenGate
    {
        /// <summary>本宿主是否已有请求在等待或绑定。</summary>
        private bool opening;
        /// <summary>仅在异步等待期间持有的来源检查，窗口退场时失效。</summary>
        private Func<bool> pendingOwner;
        /// <summary>结束本次窗口等待，不取消 YooAsset 与其他用户共享的下载。</summary>
        private TaskCompletionSource<bool> sourceLeft;
        /// <summary>窗口等待资源期间可以返回，业务命令和同步绑定仍按原规则处理。</summary>
        internal bool WaitingForAssets => sourceLeft != null;

        /// <summary>窗口或场景切换后唤醒等待者，让新页面可以立即处理自己的请求。</summary>
        internal void CheckSource()
        {
            if (pendingOwner != null && !pendingOwner()) sourceLeft?.TrySetResult(true);
        }

        /// <summary>来源失效后观察已启动的准备任务，避免迟到的异常成为未观察异常。</summary>
        /// <param name="task">已脱离窗口、仍由资源层管理的任务。</param>
        private static async Task ObserveRetiredAsync(Task task)
        {
            try { await task; }
            catch (Exception) { /* 已离开的窗口不展示共享下载的后续错误。 */ }
        }

        /// <summary>等待资料和资源，随后只向仍有效的原宿主绑定一次；所有返回路径均释放请求。</summary>
        /// <param name="prepare">准备资源；可与其他消费者共享下载任务。</param>
        /// <param name="current">读取宿主、导航版本和会话，返回是否还能投递本次结果。</param>
        /// <param name="show">资源就绪后在主线程绑定窗口。</param>
        /// <param name="report">向仍有效的来源反馈加载或绑定错误。</param>
        internal async Task<UiOpenResult> OpenAsync(Func<Task> prepare, Func<bool> current, Action show, Action<Exception> report)
        {
            if (opening) return UiOpenResult.Busy;
            opening = true;
            bool binding = false;
            try
            {
                if (!current()) return UiOpenResult.Obsolete;
                var task = prepare();
                if (!task.IsCompleted)
                {
                    pendingOwner = current;
                    var signal = sourceLeft = new TaskCompletionSource<bool>();
                    if (await Task.WhenAny(task, signal.Task) != task)
                    {
                        _ = ObserveRetiredAsync(task);
                        return UiOpenResult.Obsolete;
                    }
                    pendingOwner = null;
                    sourceLeft = null;
                }
                await task;
                if (!current()) return UiOpenResult.Obsolete;
                binding = true;
                show();
                return UiOpenResult.Opened;
            }
            catch (Exception error)
            {
                // 同步绑定可能已经切换窗口或触发路由回滚，导航版本变化不能掩盖绑定异常。
                if (!binding && !current()) return UiOpenResult.Obsolete;
                report?.Invoke(error);
                return binding ? UiOpenResult.BindFailed : UiOpenResult.LoadFailed;
            }
            finally { pendingOwner = null; sourceLeft = null; opening = false; }
        }
    }
}
