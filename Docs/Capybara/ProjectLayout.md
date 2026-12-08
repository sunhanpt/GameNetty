# 卡皮巴拉工程目录导航

## 客户端与共享玩法

业务脚本根目录为 [Capybara](../../Unity/Assets/GameScripts/GameLogic/Capybara)。`Gameplay` 下的源码同时参与客户端与服务端编译。`View` 负责团结客户端的界面和场景表现。[Session](../../Unity/Assets/GameScripts/GameLogic/Capybara/Session/AdventureSession.cs) 管理客户端的冒险命令、重试和存档快照。

| 要改什么 | 规则或入口 | 客户端表现 |
| --- | --- | --- |
| 启动、登录、读档、命令 | [LoginPanel.cs](../../Unity/Assets/GameScripts/GameLogic/UI/LoginPanel.cs)、[AdventureCommand.cs](../../Unity/Assets/GameScripts/GameLogic/Capybara/Gameplay/AdventureCommand.cs)、[AdventureSave.cs](../../Unity/Assets/GameScripts/GameLogic/Capybara/Gameplay/AdventureSave.cs) | [AdventureConnection.cs](../../Unity/Assets/GameScripts/GameLogic/Capybara/View/AdventureConnection.cs) 处理界面与冒险会话的衔接，[AdventureScreen.cs](../../Unity/Assets/GameScripts/GameLogic/Capybara/View/AdventureScreen.cs) 是冒险界面入口 |
| 营地、背包、天赋 | [Gameplay/Camp](../../Unity/Assets/GameScripts/GameLogic/Capybara/Gameplay/Camp) | [View/Camp](../../Unity/Assets/GameScripts/GameLogic/Capybara/View/Camp) 包含营地页面、弹窗和章节选择 |
| 旅途、事件、挑战、结算 | [Gameplay/Journey](../../Unity/Assets/GameScripts/GameLogic/Capybara/Gameplay/Journey) | [View/Journey](../../Unity/Assets/GameScripts/GameLogic/Capybara/View/Journey) 包含旅途日志、技能选择、转盘、战斗统计和胜利界面 |
| 技能、敌人、战斗回合 | [Gameplay/Combat](../../Unity/Assets/GameScripts/GameLogic/Capybara/Gameplay/Combat) 包含战斗结算、技能选择规则、效果执行与战报 | [View/World](../../Unity/Assets/GameScripts/GameLogic/Capybara/View/World) 包含角色、Spine、陆地、海面和木筏表现 |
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
| 团结构建菜单与冒烟验证 | [GameNettyAssets](../../Unity/Assets/Editor/GameNettyAssets)、[CapybaraSmoke](../../Tools/CapybaraSmoke) |

新增功能时，共享结算代码放到对应的 `Gameplay` 子目录，界面脚本和 Prefab 放到各自的表现与资源目录。服务端业务按 ET 的 Model、Hotfix 和运行场景归档。新增策划字段从配置源修改后统一打表。
