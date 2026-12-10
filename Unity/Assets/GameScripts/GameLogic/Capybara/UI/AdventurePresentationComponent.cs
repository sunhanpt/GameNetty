using CapybaraRebuild;

namespace ET
{
    /// <summary>当前冒险会话的表现绑定，由冒险 Prefab 绑定时创建、销毁时移除。</summary>
    [ComponentOf(typeof(AdventureSession))]
    internal sealed class AdventurePresentationComponent : Entity, IAwake
    {
        /// <summary>本会话已加载的场景界面，仅在绑定有效期间访问。</summary>
        internal AdventureScreen Screen;
    }

    /// <summary>主场景的冒险状态订阅者，将通知路由到产生变更的会话对应的界面。</summary>
    [Event(SceneType.Main)]
    internal sealed class AdventureStateChangedHandler : AEvent<Scene, AdventureStateChanged>
    {
        /// <summary>同步交付提交事件；表现资源准备由界面独立等待。</summary>
        /// <param name="scene">事件所在主 Fiber 的根场景。</param>
        /// <param name="change">产生变更的会话和提交类型。</param>
        protected override async ETTask Run(Scene scene, AdventureStateChanged change)
        {
            AdventureSession session = change.Session;
            var screen = session?.GetComponent<AdventurePresentationComponent>()?.Screen;
            if (screen != null) screen.OnStateChanged(change.Kind);
            await ETTask.CompletedTask;
        }
    }
}
