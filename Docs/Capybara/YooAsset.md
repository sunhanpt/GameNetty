# GameNetty 资源管理与热更

客户端使用 YooAsset 2.3.16 的 GameNetty 资源包。资源地址使用相对 Assets/HotUpdate 的路径，省略扩展名，例如 UI/Views/Camp、Audio/Steps 和 Scenes/Adventure。保留资源的 .meta，可以在移动文件后继续使用场景和预制体中的 GUID 引用。

| 内容 | 目录 | 收集标签与分包 |
| --- | --- | --- |
| 旅程场景 | HotUpdate/Scenes | scene，单独打包 |
| UI 预制体、图标、字体 | HotUpdate/UI、HotUpdate/Reference | ui、art，按界面子目录打包 |
| 地图与地形配置 | HotUpdate/Map、HotUpdate/Art、HotUpdate/Config/LandScenery.json | map、art，地图按图块或子目录打包 |
| 玩家、怪物及事件 Spine | HotUpdate/SpineActors、HotUpdate/EnemyRigs | actor、enemy，每个角色或怪物模型的骨骼、图集与覆盖配置同包 |
| 战斗特效及音频 | HotUpdate/Reference/CombatEffects、HotUpdate/Audio | effect、audio，按目录打包 |
| 玩法配置 | HotUpdate/Config | rules，三份旅程规则表一起打包 |
| 框架演示 | HotUpdate/Adventure | demo，按各演示地图及界面打包 |

主场景 Assets/Scenes/main.unity、登录封面、Router 地址和资源服务器地址随 Player 发布。团结编辑器直接打开主场景运行时，YooAsset 使用模拟模式读取工程资源。

## 构建和发布

1. 在团结编辑器中切到要发布的平台，执行 **GameNetty → YooAsset → Build Content**。构建产物位于 Unity/Bundles/<平台>/GameNetty/<版本>，同一份资源会复制到 Unity/Assets/StreamingAssets/yoo/GameNetty，供首次构建 Player 使用。各平台分别构建。
2. 保持 GameAssetDelivery.json 中的 cdnRoot 为空时，Player 使用构建时内置的资源。接入热更时，在构建 Player 前填入对应平台的 HTTPS 发布目录。可填写 fallbackCdnRoot 指向同版本的备用目录。
3. 后续纯资源更新重新执行 **Build Content**。将所需的平台版本目录内容发布到该平台的 CDN 目录。先上传哈希命名的 Bundle 和版本化清单，最后覆盖 GameNetty 的 .version 文件。客户端下次启动并进入游戏时读取资源版本。原生端按入口标签下载缺少的包，WebGL 和微信小游戏分批异步预加载对应入口的资源。
4. 修改 GameData.json、OfflineJourneyStops.json 或 JourneyEventModels.json 时，资源包和 .NET 服务端需要用同一提交重新构建并一起发布。客户端进程会使用启动后加载的资源版本，已经打开的客户端需要重新启动才能使用新版本。

命令行构建使用团结编辑器的 -executeMethod GameNetty.Editor.GameNettyAssetBuild.Build。可通过环境变量 GAMENETTY_ASSET_VERSION 指定版本，默认使用 UTC 时间生成版本号。
