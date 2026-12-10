# 卡皮巴拉工程目录导航

## 客户端与共享玩法

业务脚本根目录为 [Capybara](../../Unity/Assets/GameScripts/GameLogic/Capybara)。`Gameplay` 下的源码同时参与客户端与服务端编译。`UI` 管理客户端界面，`World` 绘制地图和角色。[Session](../../Unity/Assets/GameScripts/GameLogic/Capybara/Session/AdventureSession.cs) 由登录会话持有，集中管理修订号、命令重试和权威快照。主场景发布提交事件，表现层按事件准备资源。实施步骤、重试约定和验收结果见[冒险客户端数据与表现改造](AdventureStateFlow.md)。

| 要改什么 | 规则或入口 | 客户端表现 |
| --- | --- | --- |
| 客户端启动、后台运行 | [Bootstrap](../../Unity/Assets/GameScripts/GameLogic/Bootstrap) | `Init` 初始化主 Fiber 与 UI 管理器，`RuninBackGround` 设置后台运行 |
| 冒险进度与网络协议 | [Session](../../Unity/Assets/GameScripts/GameLogic/Capybara/Session) 持有会话状态 | [AdventureClient.cs](../../Unity/Assets/GameScripts/GameLogic/NetClient/Adventure/AdventureClient.cs) 承接冒险 RPC，复用 [ClientSender](../../Unity/Assets/GameScripts/GameLogic/NetClient/ClientSender) 通用发送组件 |
| UI 管理和通用控件 | [UI/Framework](../../Unity/Assets/GameScripts/GameLogic/Capybara/UI/Framework) 管理宿主、返回导航和开窗请求 | [UI/Shared](../../Unity/Assets/GameScripts/GameLogic/Capybara/UI/Shared) 提供多个业务界面共用的控件代码 |
| 启动、登录、读档、命令 | [LoginPanel.cs](../../Unity/Assets/GameScripts/GameLogic/Login/LoginPanel.cs)、[AdventureCommand.cs](../../Unity/Assets/GameScripts/GameLogic/Capybara/Gameplay/AdventureCommand.cs)、[AdventureSave.cs](../../Unity/Assets/GameScripts/GameLogic/Capybara/Gameplay/AdventureSave.cs) | [AdventureConnection.cs](../../Unity/Assets/GameScripts/GameLogic/Capybara/UI/AdventureConnection.cs) 处理界面与冒险会话的衔接，[AdventureScreen.cs](../../Unity/Assets/GameScripts/GameLogic/Capybara/UI/AdventureScreen.cs) 是冒险界面入口 |
| 营地、背包、天赋 | [Gameplay/Camp](../../Unity/Assets/GameScripts/GameLogic/Capybara/Gameplay/Camp) | [UI/Camp](../../Unity/Assets/GameScripts/GameLogic/Capybara/UI/Camp) 包含营地页面、弹窗和章节选择 |
| 旅途、事件、挑战、结算 | [Gameplay/Journey](../../Unity/Assets/GameScripts/GameLogic/Capybara/Gameplay/Journey) | [UI/Journey](../../Unity/Assets/GameScripts/GameLogic/Capybara/UI/Journey) 包含旅途日志、技能选择、转盘、战斗统计和胜利界面 |
| 技能、敌人、战斗回合 | [Gameplay/Combat](../../Unity/Assets/GameScripts/GameLogic/Capybara/Gameplay/Combat) 包含战斗结算、技能选择规则、效果执行与战报 | [World](../../Unity/Assets/GameScripts/GameLogic/Capybara/World) 包含角色、Spine、陆地、海面和木筏表现 |
| 配置读取、资源加载 | [Gameplay/Config](../../Unity/Assets/GameScripts/GameLogic/Capybara/Gameplay/Config) 读取 Luban 索引与记录 | [Assets](../../Unity/Assets/GameScripts/GameLogic/Capybara/Assets) 管理 YooAsset 加载、预加载和交付模式 |

## 服务端、配置与资源

| 用途 | 位置 |
| --- | --- |
| Gate 营地请求、冒险命令、进度存取 | [Server/Hotfix/Capybara/Gate](../../Server/Hotfix/Capybara/Gate) 和 [Server/Model/Capybara/Gate](../../Server/Model/Capybara/Gate) |
| Realm 微信账号登录与账号数据 | [Server/Hotfix/Capybara/Realm](../../Server/Hotfix/Capybara/Realm) 和 [Server/Model/Capybara/Realm](../../Server/Model/Capybara/Realm) |
| 服务端共享规则的编译入口 | [CapybaraRules.csproj](../../Server/CapybaraRules/CapybaraRules.csproj) 直接引用客户端工程里的 `Gameplay` 源码，并内嵌同批冒险配置 |
| 协议定义 | [Config/Proto](../../Config/Proto) |
| 策划编辑、打表与生成物 | [配置源](../../Config/Excel/AdventureConfig) → [打表脚本](../../Tools/Luban/GenConfig_Adventure.bat) → [生成的 C#](../../Unity/Assets/GameScripts/GameProto/Generate/AdventureConfig) 与 [运行时二进制](../../Unity/Assets/HotUpdate/Config/Adventure) |
| 首场景与登录 Prefab | [main.unity](../../Unity/Assets/Scenes/main.unity)、[LoginPanel.prefab](../../Unity/Assets/Prefabs/LoginPanel.prefab) |
| 热更场景、界面和资源 | [HotUpdate](../../Unity/Assets/HotUpdate)；[UI/Views](../../Unity/Assets/HotUpdate/UI/Views) 存界面，[UI/Parts](../../Unity/Assets/HotUpdate/UI/Parts) 和 [UI/Widgets](../../Unity/Assets/HotUpdate/UI/Widgets) 存可复用部件 |
| UI 回归与性能 | [PlayMode 用例](../../Unity/Assets/Tests/UI)、[真机日志汇总脚本](../../Tools/SummarizeUiPerf.py) |
| ET 框架说明与迁移进度 | [ET 文档](../ET) 收录登录、Actor 与服务端运行机制；[迁移计划](迁移计划.md) 记录各模块的迁移范围与验收进度 |
| 团结构建菜单与冒烟验证 | [GameNettyAssets](../../Unity/Assets/Editor/GameNettyAssets)、[CapybaraSmoke](../../Tools/CapybaraSmoke) |

新增功能时，共享结算代码放到对应的 `Gameplay` 子目录，界面脚本和 Prefab 放到各自的表现与资源目录。服务端业务按 ET 的 Model、Hotfix 和运行场景归档。新增策划字段从配置源修改后统一打表。

页面宿主、模态栈、预制体接入与验证见 [uGUI 页面与弹窗](UiArchitecture.md)。
