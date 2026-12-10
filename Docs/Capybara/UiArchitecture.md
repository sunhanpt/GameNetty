# GameNetty 的 uGUI 页面与弹窗

## 工程入口

| 找什么 | 目录 | 从哪里看起 |
| --- | --- | --- |
| UI 框架 | [Capybara/UI/Framework](../../Unity/Assets/GameScripts/GameLogic/Capybara/UI/Framework) | `UiManagerComponent` 查找前台宿主，`UiHost` 管页面与窗口，`UiOpenGate` 处理异步请求 |
| 冒险界面入口 | [Capybara/UI](../../Unity/Assets/GameScripts/GameLogic/Capybara/UI) | `AdventurePresentationComponent` 接收 ET 通知，`AdventureScreen` 绑定页面，`AdventureViewId` 定位 Prefab，`UiPerformance` 采样 |
| 具体界面与控件 | [Camp](../../Unity/Assets/GameScripts/GameLogic/Capybara/UI/Camp)、[Journey](../../Unity/Assets/GameScripts/GameLogic/Capybara/UI/Journey)、[Shared](../../Unity/Assets/GameScripts/GameLogic/Capybara/UI/Shared) | 商店与装备详情放在 Camp，旅途事件与撤退放在 Journey，通用控件放在 Shared |
| 登录界面 | [GameLogic/Login](../../Unity/Assets/GameScripts/GameLogic/Login)、[LoginPanel.prefab](../../Unity/Assets/Prefabs/LoginPanel.prefab) | 首场景直接引用登录 Prefab。登录脚本在 GameLogic 程序集中调用网络与读档入口 |
| 热更 UI 资源 | [Views](../../Unity/Assets/HotUpdate/UI/Views)、[Widgets](../../Unity/Assets/HotUpdate/UI/Widgets)、[Parts](../../Unity/Assets/HotUpdate/UI/Parts) | Views 存整页、窗口和宿主，Widgets 存可单独实例化的控件，Parts 按功能保存可按节点路径取用的布局模板 |
| 验证 | [Tests/UI](../../Unity/Assets/Tests/UI) | `UiHostTests` 覆盖宿主与路由，`UiOptimizationTests` 覆盖余额刷新、界面重绑和异步开窗 |

## 从玩家点开一个窗口说起

在营地点击章节选择，表现层先等待 YooAsset 准备营地详情资源，然后从当前角色快照绑定章节列表。点击“里程碑奖励”会压入一层窗口。此时章节列表仍保留实例、选中的章节和滚动位置，只有里程碑窗口能接收输入。关闭里程碑后，宿主把输入交还给章节列表。若此时收到了新的权威快照，同页重绘可调用 `ReplacePage(prefab, preserveNavigation: true)`，再用 `RestoreNavigation()` 绑定当前路径；切换业务页面时默认清空路径。

## 职责和入口

| 职责 | 工程入口 | 持有的内容 |
| --- | --- | --- |
| 数据与命令 | AdventureSession、AdventureSessionSystem | 服务端快照、版本、命令确认与重试 |
| 业务表现 | AdventureScreen 及 Camp、Journey 各模块 | 把当前快照绑定到界面、把按钮意图交给游戏层、协调播放和异步资源 |
| 跨场景调度 | UiManagerComponent、UiManagerComponentSystem | 当前主 Fiber 已绑定的宿主及其前台次序，统一分派返回动作 |
| 页面与窗口 | UiHost、UiHost.Navigation | 当前页面、打开的窗口、可恢复路由、当前输入归属 |
| 场景衔接 | UiHost.Scene、LoginPanel | 首屏页面实例，切换场景时暂停和恢复的根节点 |
| 具体控件 | RetreatDialogView、各个 UI Prefab | 序列化按钮、布局、文字和回调绑定 |
| 资源 | GameAssets、AdventureViewId | YooAsset 地址、准备分组与资源句柄；宿主只管理实例 |

## 跨场景 UI 入口

主 Fiber 初始化时在 ET 根场景创建一个 `UiManagerComponent`。登录首屏绑定后登记登录宿主。叠加加载冒险场景期间登录宿主暂停，管理器暂时没有可用宿主。冒险首次绑定成功后才登记冒险宿主。退出冒险时先注销它，登录场景恢复后原宿主自动重新可用。加载或绑定失败也走同一条恢复路径。

已知所属界面的按钮直接使用自己的宿主。跨场景表现代码在主线程从根场景查询，例如：

```csharp
var manager = root.GetComponent<UiManagerComponent>();
if (manager.TryGetActiveHost(out var host))
    host.OpenDialog(prefab, UiDialogScope.Scene);
```

`prefab` 为已准备好的弹窗模板。切换空档返回 `false`，查询不排队。需要持续显示的业务提示由业务层保留状态，界面就绪后按当时状态显示。异步加载完成时，跟随当前场景的提示重新查询宿主；只属于发起场景的操作还应核对原宿主与会话。全局 Esc 由主场景分派一次，宿主在业务允许返回时交给栈顶窗口。

## 层级与关闭规则

宿主 Prefab 位于 `Unity/Assets/HotUpdate/UI/Views/UiHost.prefab`。冒险世界绘制在宿主后方。页面、弹窗、非交互反馈依次叠放在同一安全区内。

| 范围 | 例子 | 所有权 |
| --- | --- | --- |
| 主页面 | 营地、旅程 | ReplacePage 替换唯一页面 |
| Page 弹窗 | 章节选择、扫荡确认、已学技能、撤退确认 | 压在当前页上，页面替换时一起释放 |
| Scene 弹窗 | GM、战斗统计 | 跨页面重绘存活，由所属功能关闭 |
| Recovery 弹窗 | 存档同步失败的重试或返回登录 | 优先于普通窗口，只接受恢复流程提供的动作 |
| Feedback | 加载提示、错误文字、金币动画 | 保持可见并允许指针穿透 |

每个弹窗由 Prefab 中的全屏输入遮罩承载。只有栈顶外框启用交互，下层页面与窗口保持可见。关闭时先停用实例，再由 Unity 帧末回收。Esc 将返回动作交给栈顶；选技、结算、重试等需要明确选择的步骤可以省略返回回调。回收实例时，由 YooAsset 继续按资源组的既有策略管理资源句柄。

## 已接入的界面

登录场景内置 LoginPanel 和宿主引用。进入冒险时暂停登录场景，返回登录或加载失败时恢复原页面。冒险侧的 42 个视图按下表定位，名称与 `AdventureViewId` 及同名 Prefab 对应。

| 功能 | 视图 |
| --- | --- |
| 主界面、世界与日志 | Camp、Journey、World、JourneyJournal |
| 营地与章节 | PlayerProfile、ChapterPicker、ChapterMilestones、ChapterSweep、ChapterRewards、ChallengePicker、CampUnlockNotice |
| 商店、装备与库存 | Shop、PurchasePreview、Equipment、EquipmentSlot、EquipmentDetails、GearUtility、MountCatalog、CampItems、ChestInventory、ChestRates、ChestRewards |
| 天赋 | Talent、TalentPreview、TalentTip、TalentResult、TalentNotice、InputShield |
| 技能与事件选择 | SkillSelection、LearnedSkills、SkillDetails、AngelChoice、DemonChoice、ChestChoice |
| 战斗、演出与结算 | FortuneWheel、FortuneResult、DamageStatistics、JourneyCoinReward、AdventureResult、ChallengeResult、Retreat |
| 开发入口 | GmPicker |

加载错误、存档错误文字和同步恢复按钮复用 Widgets 中的 LoadError、SaveError 和 SaveRecovery。列表项、状态栏和演出部件跟随各自页面释放。

## 新增窗口的接入方式

1. 在 `UI/Views` 制作窗口 Prefab。可共享的部件放入 `UI/Widgets`。窗口引用通过 Inspector 绑定。撤退确认窗口提供了一个可直接参照的实现。
2. 把资源名加入 `AdventureViewId`，在 `GameAssets.GetUiGroup` 核对预加载分组。通过 `OpenWithAssetsAsync` 准备所需数据和资源。等待结束时检查发起窗口仍是活动窗口。
3. 一次性窗口通过 `OpenPageDialog` 打开；跨页窗口使用 `UiHost.OpenDialog` 并指定范围。关闭时传入打开操作返回的实例。需要从当前快照重绘的营地详情用 `Navigate` 进入，嵌套详情用 `PushRoute`，返回用 `PopRoute`。
4. 按钮调用表现层提供的操作。需要改变存档的动作进入冒险命令流程，等 ET 提交事件后再更新显示。局部提示、返回和切换选中项直接更新表现。
5. 窗口由宿主管理时，通过宿主关闭；列表条目、动画粒子等页面内对象继续由页面管理。发布到微信小游戏时需要同时构建客户端脚本和包含新宿主、撤退窗口的 YooAsset 资源包。

## 验证

`Unity/Assets/Tests/UI/UiHostTests.cs` 是 PlayMode 回归入口。用例使用工程里的实际 Prefab，覆盖登录场景暂停和恢复、多层返回、输入遮挡、页面重绘、过期关闭请求、恢复窗口优先级和撤退按钮重新绑定。在团结 Test Runner 的 PlayMode 标签运行 `GameNetty.Tests.UiHostTests`。

设计参考了 Unity 的 MVP 职责划分和 UnityScreenNavigator 的页面及模态窗口导航。项目继续使用现有 uGUI、ET 和 YooAsset 依赖。[Unity Learn](https://learn.unity.com/course/design-patterns/tutorial/build-a-modular-codebase-with-mvc-and-mvp-programming-patterns) · [UnityScreenNavigator](https://github.com/Haruma-K/UnityScreenNavigator)

## 营地刷新与窗口绑定

在营地冒险页收到完整存档时，表现层先比较前后两份快照。只有金币或体力变化时，原位更新钱包、出发与休整按钮、相关提醒、章节重玩与扫荡状态。此路径保留章节窗口、列表实例与滚动位置。章节、背包、解锁等结构变化，或其他营地页签和弹窗显示时，沿用完整重绘。新增存档字段时应同步检查 `CampBalanceUpdate` 的判断并增加相应回归用例。

商店的固定钱包和分类页签，以及装备详情的图标、材料、操作按钮都由各自的 Prefab 持有。商店复用页实例，切换分类时替换商品行。装备详情每次绑定覆盖所选装备的操作；穿脱和强化继续通过营地表现层提交既有命令。重复绑定与解绑回归入口为 `GameNetty.Tests.UiOptimizationTests`。

异步窗口通过 `OpenWithAssetsAsync` 等待资料与 YooAsset 准备。资源就绪时校验 ET 会话、来源窗口和导航版本。结果 `Opened` 表示同步绑定成功，`Busy` 表示已有前台操作，`Obsolete` 表示来源已离开，`LoadFailed` 和 `BindFailed` 区分准备和绑定错误。失败会释放请求，用户可以重新点击。等待期间从来源窗口返回或退出会话，表现层会结束该请求并释放开窗入口；共享下载继续遵循资源层的生命周期。

## 微信真机性能采样

1. 使用同一台手机、同一份存档、资源版本及微信开发包。从冷启动进入营地，记录机型、构建版本和资源包是否已下载。
2. 依次进入商店、装备页、同一件装备详情，每次返回到同一起点。在同一进程内重复整组操作至少五次。随后从营地进入旅程，再返回登录，导出含 `[UiPerf]` 的完整日志。
3. 在工程根目录运行 `python Tools/SummarizeUiPerf.py device.log`。一次传入单个设备的单次进程日志。首开为该视图在进程中的第一次成功打开。若需要验证下载开销，应另测清空资源缓存后的首开。
4. 对比首开与复开的总耗时，再看同步绑定耗时及绑定线程的分配。分配值 -1 表示平台未提供计数。离开营地与卸载冒险场景后的采样分别标为 `CampToJourney` 和 `AdventureUnloaded`。内存口径为 Unity 已分配内存与托管堆使用量。需要衡量整个小游戏的峰值时，同步记录微信真机性能面板。

在同一设备上验证复开时反复创建的条目是瓶颈后，优先评估复用该类条目。通过相同操作序列复测耗时、分配与退出后的常驻内存，再决定是否保留缓存。
