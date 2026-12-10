using ET;
using System;
using System.Reflection;
using UnityEngine;

/// <summary>在首场景注册 ET 单例并把 Unity 帧循环接入 Fiber 调度。</summary>
public class Init : MonoBehaviour
{
    /// <summary>启动事件完成后可供客户端业务访问的 ET 主场景。</summary>
    public static Scene Root { private set; get; }
    
    /// <summary>在主场景初始化完毕时保留业务层可访问的场景引用。</summary>
    [Event(SceneType.Main)]
    public class OnAppStartInitFinish : AEvent<Scene, AppStartInitFinish>
    {
        /// <summary>在主场景启动事件送达后保存可供客户端访问的 ET 根场景。</summary>
        /// <param name="root">启动事件所属的 ET 主场景。</param>
        /// <param name="args">ET 发布的应用启动完成事件。</param>
        protected override async ETTask Run(Scene root, AppStartInitFinish args)
        {
            await ETTask.CompletedTask;

            Log.Warning("On AppStartInit Finish");

            root.AddComponent<UiManagerComponent>();
            Root = root;
        }
    }

    /// <summary>从 Unity 启动回调调度客户端异步初始化。</summary>
    private void Start()
    {
        this.StartAsync().Coroutine();
    }

    /// <summary>注册日志、时钟、Fiber 与业务程序集，再调用 ET.Entry.Start。</summary>
    private async ETTask StartAsync()
    {
        DontDestroyOnLoad(gameObject);

        AppDomain.CurrentDomain.UnhandledException += (sender, e) => { Log.Error(e.ExceptionObject.ToString()); };

        World.Instance.AddSingleton<ET.Logger>().Log = new UnityLogger();
        ETTask.ExceptionHandler += Log.Error;

        World.Instance.AddSingleton<TimeInfo>();
        World.Instance.AddSingleton<FiberManager>();

        await ETTask.CompletedTask;

        Log.Debug($"StartAsync");

        // GameNetty.Runtime (Assembly)
        Assembly runtime = typeof(Entry).Assembly;

        World.Instance.AddSingleton<CodeTypes, Assembly[]>(new[]
        {
            typeof(Entity).Assembly,
            // GameNetty.Runtime (Assembly)
            typeof(Entry).Assembly,
            // Assembly-CSharp (Assembly)
            typeof(Init).Assembly,
            // GameProto (Assembly)
            typeof(C2G_Ping).Assembly,
            // GameLogic (Assembly)
            typeof(PingComponent).Assembly,
            // 冒险数据提交事件与表现订阅者。
            typeof(AdventureSession).Assembly
        });

        IStaticMethod start = new StaticMethod(runtime, "ET.Entry", "Start");
        start.Run();
    }

    /// <summary>每帧先更新 ET 时钟，再执行 Fiber 常规更新。</summary>
    private void Update()
    {
        TimeInfo.Instance.Update();
        FiberManager.Instance.Update();
        if (Input.GetKeyDown(KeyCode.Escape)) Root?.GetComponent<UiManagerComponent>()?.RequestBack();
    }

    /// <summary>在 Unity 帧末阶段驱动 Fiber 的延迟更新。</summary>
    private void LateUpdate()
    {
        FiberManager.Instance.LateUpdate();
    }

    /// <summary>应用退出时释放 ET World。</summary>
    private void OnApplicationQuit()
    {
        Root = null;
        World.Instance.Dispose();
    }
}
