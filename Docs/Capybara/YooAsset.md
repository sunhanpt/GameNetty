# GameNetty 资源管理与热更

版本清单、资源选择和缓存实现见 [YooAsset 版本资源选择与增量更新](YooAssetVersionAndIncrementalUpdate.md)。

客户端使用 YooAsset 2.3.16 的 GameNetty 资源包。资源地址使用相对 Assets/HotUpdate 的路径，省略扩展名，例如 UI/Views/Camp、Audio/Steps 和 Scenes/Adventure。保留资源的 .meta，可以在移动文件后继续使用场景和预制体中的 GUID 引用。

| 内容 | 目录 | 收集标签与分包 |
| --- | --- | --- |
| 旅程场景 | HotUpdate/Scenes | scene，单独打包 |
| UI 预制体、图标、字体 | HotUpdate/UI、HotUpdate/Reference | ui、art，预制体按使用阶段打包，图标按目录、字体按文件打包 |
| 地图与地形配置 | HotUpdate/Map、HotUpdate/Art、HotUpdate/Config/Adventure/landprofiles.bytes | map、art，地图按图块或子目录打包 |
| 玩家、怪物及事件 Spine | HotUpdate/SpineActors、HotUpdate/EnemyRigs | actor、enemy，每个角色或怪物模型的骨骼、图集与覆盖配置同包 |
| 战斗特效及音频 | HotUpdate/Reference/CombatEffects、HotUpdate/Audio | effect、audio，按目录打包 |
| 玩法配置 | HotUpdate/Config/Adventure | 登录索引、营地正文、挑战正文分别打包 |

主场景 Assets/Scenes/main.unity、登录封面、Router 地址和资源服务器地址随 Player 发布。团结编辑器默认使用模拟模式读取工程资源，可以通过 YooAsset 菜单切换到本地 Bundle。

## 微信小游戏分包与进营地

团结的微信构建配置使用小游戏包内加载，将压缩的 Wasm 代码和 Brotli 启动数据分别交给 SDK 的 `wasmcode`、`data-package` 分包。分包声明由团结导出时生成。当前 HTTP IP 登录环境使用开发构建，Player 的 HTTP 下载选项保持为「仅开发构建允许」。切换登录入口到 HTTPS 后可用发布构建测试包体和加载耗时。

| 时机 | 下载内容与表现 |
| --- | --- |
| 首次进入营地 | 检查版本并加载规则表。根据存档加载旅程场景、营地界面、通用字体和主角资源。营地按钮可用后，后台补齐当前章节的地图图块，再预取旅程界面的预制体。 |
| 进入营地后的静默下载 | 主界面显示后自动开始。先缓存当前章节地图、旅程和技能界面、营地详情、商店与装备的 Bundle 及其依赖，最多同时下载 2 个。高优先级完成后，以单文件并发补齐当前清单中的其余 Bundle。 |
| 打开营地功能 | 从缓存加载对应界面。玩家提前打开功能时可直接请求所需文件，后台暂停派发新下载，正在传输的同一文件可以复用。 |
| 进入旅程 | 继续已进行的冒险，或从营地开启章节时，加载旅程界面、当前地图和当下状态所需资源。普通营地不等待冒险资源。 |
| 旅程中 | 遇敌提示出现后可后台预取通用战斗资源。进入战斗加载当前敌人模型，技能选择加载当次候选图标，点开技能册时再加载已学习技能的图标。转盘与结算按状态加载。旅程事件备用图集单独打包。 |

客户端在新状态资源就绪后才应用对应的服务器快照。加载失败时可以通过游戏内的「同步进度」重试。营地背景下载失败时仍保留已可操作的营地界面。首进营地的角色名称使用已有的通用字体，省去单独下载另一套字体。

微信和 WebGL 的资源预加载共用 6 个加载名额。一个地址完成就开始下一个，同时请求相同地址和类型会复用同一个任务。回到营地或切换营地地图后，待旧画面销毁、资源准备完成，保留当前地图所需的资源，释放旧地图、普通敌人骨骼与战斗专用特效。通用 UI 和主角继续复用。退出旅程场景时也会回收这批世界资源。

营地使用 `Magic.ttf`，后备字体 `AdventureFallback.ttf` 只包含主字体缺少的字形。完整字库保留在 `AdventureFont.ttf`。替换任一源字体后，在项目根目录执行 `powershell -NoProfile -File Tools/Build-AdventureFallbackFont.ps1`，脚本逐个校验补充码位后才写入输出。重新构建微信资源包后，可对比清单中营地依赖的去重 Bundle 字节数；在真机上分别记录冷缓存进营地时间和连续三个章节返回营地后的内存。

按同一份旧构建清单 `20261203124035460` 的 Bundle 大小估算，首次进入普通营地前等待的资源由约 39.61 MiB 降至约 22.28 MiB。此估算使用旧布局的依赖和文件大小，只统计 YooAsset Bundle。新分包的实际下载量以重新构建后的清单和真机记录为准。

验收时使用清缓存后的首次进入营地统计下载字节和耗时，并区分按钮可操作与地图背景完整显示两个时间点。用另一个已进入战斗的存档验证恢复流程，再检查首次打开商店、天赋和结算技能册时的下载记录。

在团结的微信小游戏目标下，先用 **GameNetty → YooAsset → Build and Upload to COS…** 发布新资源版本，再导出小游戏到新目录。微信开发者工具打开该目录后，可以分别检查 `game.json` 的分包声明、进入营地前的资源下载量和首次遇敌时加载的 Bundle。

微信 SDK 导出完成后会运行 [WeixinExportFiles.cs](../../Unity/Assets/Editor/GameNettyAssets/WeixinExportFiles.cs)。如果导出目录缺少 `plugins/check-update.js`，它会从当前安装的 SDK 模板复制一份，避免微信开发者工具在复用项目目录时因找不到该文件而上传失败。只有 SDK 配置启用更新提示时，入口脚本才会引用它。

## 构建和发布

主游戏 UI 位于 `Assets/HotUpdate/UI`。调整 Prefab 的节点或脚本绑定后，随匹配的客户端一起验证新版资源包。登录界面位于 `Assets/Prefabs`，随客户端构建。

1. 在团结编辑器中切到要发布的平台，执行 **GameNetty → YooAsset → Build Content**。构建产物位于 Unity/Bundles/<平台>/GameNetty/<版本>，同一份资源会复制到 Unity/Assets/StreamingAssets/yoo/GameNetty，供首次构建 Player 使用。各平台分别构建。
2. 构建 Player 前在 GameAssetDelivery.json 配置对应平台的 COS 目录。微信小游戏优先使用 weixinCosRoot，其余平台使用 cosRoot。未配置远程地址时使用内置资源。
3. 后续纯资源更新重新执行 **Build Content**，按下方流程发布该平台的版本目录。客户端下次启动并进入游戏时读取资源版本。原生端按入口标签下载缺少的包，WebGL 和微信小游戏按并发上限异步预加载对应入口的资源。
4. 修改玩法源表后先运行 Luban 生成命令。资源包和 .NET 服务端使用同一份生成结果。已经打开的客户端需要重新启动才能使用新版本。

### Luban 配表

在 [Config/Excel/AdventureConfig](../../Config/Excel/AdventureConfig) 修改源表，然后运行 [GenConfig_Adventure.bat](../../Tools/Luban/GenConfig_Adventure.bat)。现有的客户端和服务端 Luban 脚本也会调用它。

- 源表沿用 JSON。Luban 根据 `AdventureConfig.xml` 校验字段类型并生成 C# 读取器与 `.bytes`。像 `Challenge.rewardStage` 这样的可空列表使用 `{"values": [...]}`，省略字段表示未配置。
- 新增玩法字段时，在规则模型和 [AdventureConfigMapping.cs](../../Unity/Assets/GameScripts/GameLogic/Capybara/Gameplay/Config/AdventureConfigMapping.cs) 中补齐对应字段的读取。
- 客户端从 YooAsset 加载 `.bytes`。服务端将共享玩法 `.bytes` 嵌入 `CapybaraRules.dll`。`landprofiles.bytes` 仅用于客户端表现。索引格式、加载时机和验证方法见 [冒险策划表按需加载](AdventureConfigOnDemand.md)。
- 首次切换到 Luban 需要一起发布新版客户端、YooAsset 资源包和服务端。后续仅调整配置数据时，两端使用同一份新规则字节。

命令行构建使用团结编辑器的 -executeMethod GameNetty.Editor.GameNettyAssetBuild.Build。可通过环境变量 GAMENETTY_ASSET_VERSION 指定版本，默认使用 UTC 时间生成版本号。

## 微信资源 CDN

微信包在 `GameAssetDelivery.json` 中使用 `weixinCdnRoot` 指定主下载目录，当前为 `https://cdn.pixeltiger.cn/gamenetty/WeixinMiniGame`。`weixinCosRoot` 用于备用下载和 COS 发布。需要恢复直连 COS 时，清空 `weixinCdnRoot` 并重新导出小游戏。登录域名由 `GameNettyRouterHost.txt` 单独管理。

1. 在腾讯云 CDN 添加资源域名，选择北京的 COS 桶 `gamecapibala-1435959426` 为源站。从桶根回源，使请求中的 `/gamenetty/WeixinMiniGame/` 与对象键一致。保留当前热更前缀的读取策略。
2. 为资源域名配置 HTTPS 证书，在 DNS 添加 CDN 控制台分配的 CNAME。为 `/gamenetty/WeixinMiniGame/GameNetty.version` 设置不缓存，使用内容哈希命名的 Bundle 可以长时间缓存。
3. 比较 CDN 与 COS 上同一路径的 `GameNetty.version` 正文，确认是相同版本号，再下载该版清单和其中一个 Bundle。微信后台的 request 和 downloadFile 合法域名均加入 CDN 和备用 COS 域名。
4. 验证成功后填写 `weixinCdnRoot` 并重新导出小游戏。真机首次下载或更新资源时，在 Network 面板核对资源请求的主机名。

## 腾讯云 COS 直连

微信小游戏的 HTTPS 资源目录已写入 [GameAssetDelivery.json](../../Unity/Assets/Resources/GameAssetDelivery.json)。每个平台使用独立目录。可按需填写提供相同资源的 fallbackCosRoot。

~~~json
{
  "cosRoot": "",
  "weixinCdnRoot": "https://cdn.pixeltiger.cn/gamenetty/WeixinMiniGame",
  "weixinCosRoot": "https://gamecapibala-1435959426.cos.ap-beijing.myqcloud.com/gamenetty/WeixinMiniGame",
  "fallbackCosRoot": ""
}
~~~

- 在 COS 控制台打开 `gamecapibala-1435959426` 的 **权限管理 → Policy 权限设置 → 策略语法**。将 [CosPublicReadPolicy.json](CosPublicReadPolicy.json) 中的 Statement 合并到已有策略。如果当前没有策略，使用整个 JSON。该语句仅授予 `gamenetty/WeixinMiniGame/` 下对象的 GET 和 HEAD 权限。上传由发布账号执行。 [COS 授权策略使用指引](https://cloud.tencent.com/document/product/436/31923)
- WebGL 页面与 COS 跨域时，在桶的 CORS 规则中允许实际页面来源发起 GET 和 HEAD。微信小游戏把 COS 的 HTTPS 域名填入 request 和 downloadFile 合法域名。 [COS 跨域规则](https://cloud.tencent.cn/document/product/436/13318) · [团结微信小游戏部署](https://docs.unity.cn/cn/tuanjiemanual/1.6/Manual/UploadWeixinMiniGame.html)
- 在 CAM 控制台创建专用子用户，将 [CosPublisherCamPolicy.json](CosPublisherCamPolicy.json) 保存为自定义策略并关联到该用户，再在子用户的 API 密钥页新建密钥。策略允许 COSCLI 检索此桶，并在微信小游戏资源前缀下上传对象。 [CAM 子用户与策略](https://cloud.tencent.com/document/product/436/68280) · [COSCLI 上传权限](https://cloud.tencent.com/document/product/436/63669)

### 发布机器初始化

本机使用已校验的 COSCLI v1.0.9。在仓库根目录打开 PowerShell 执行以下命令。若换发布机器，可将 COSCLI 放入 PATH，或向发布脚本传入 -CosCliPath。

~~~powershell
& '.\Logs\cos-tools\coscli.exe' config init
~~~

| 配置项 | 值 |
| --- | --- |
| SecretId、SecretKey | CAM 子用户密钥，在本机交互输入 |
| SessionToken | 子用户 API 密钥留空 |
| Mode | SecretKey |
| Bucket Name | gamecapibala-1435959426 |
| Bucket Endpoint | cos.ap-beijing.myqcloud.com |
| Bucket Alias | 可留空 |

COSCLI 默认使用当前系统用户目录中的 .cos.yaml。也可以通过 -CosConfigPath 指向已有的专用配置文件，配置文件留在仓库外。 [COSCLI 安装与配置](https://cloud.tencent.com/document/product/436/63144)

### 构建并发布

日常更新可在团结编辑器选择 **GameNetty → YooAsset → Build and Upload to COS…**。菜单按当前构建目标生成资源包，检查版本、清单和 Bundle 哈希，再显示目标平台、版本和 COS 地址。选择 **上传并切换版本** 才会启动发布。选择 **仅保留本地包** 会保留本次构建。发布使用当前 Windows 用户的 COSCLI 配置。

上传时，团结后台任务和 PowerShell 终端都会显示当前文件、完成数量和已完成文件的总大小。进度在文件上传成功时推进，线上版本回读校验完成后到达 100%。每次发布的独立日志位于 `Logs/asset-release`，记录上传耗时、COSCLI 输出、访问校验和失败原因。团结的发布结果弹窗可以直接打开日志。单独运行上传脚本时也可以通过 `-LogPath` 指定日志路径。

在团结编辑器里保存并关闭当前工程，避免批处理争用同一工程。以下命令依次启动团结、构建微信小游戏资源、验证输出，再调用 COS 发布脚本。首次发布前先确认目录读权限已应用。

~~~powershell
.\Release-GameAssets.ps1 -WhatIf
.\Release-GameAssets.ps1
~~~

使用 -BuildOnly 可仅构建资源。默认根据 ProjectVersion.txt 寻找团结 Hub 安装的编辑器；其他安装路径通过 -TuanjiePath 指定。构建日志位于 Logs/asset-release。

团结 1.6 的微信子平台构建输出位于 `Unity/Bundles/MiniGame/GameNetty/<版本>`。编辑器菜单会识别当前微信子平台并选用 weixinCosRoot。如果用脚本发布已经生成的 MiniGame 包，先确认该包由微信子平台构建，再明确传入 COS 地址。可以先用 -WhatIf 检查目标和本地文件。

~~~powershell
$cosRoot = (Get-Content '.\Unity\Assets\Resources\GameAssetDelivery.json' -Raw | ConvertFrom-Json).weixinCosRoot
.\Publish-GameAssetsToCos.ps1 -BuildDirectory '.\Unity\Bundles\MiniGame\GameNetty\202611300001' -CosRoot $cosRoot
~~~

脚本按构建报告上传 Bundle 和该版本的清单，确认 COS 可以匿名读取清单和一个 Bundle 后，再更新 GameNetty.version。后续版本继续使用同一 COS 目录，版本号只出现在清单和校验文件的文件名中。Bundle 地址使用内容哈希，内容相同的 Bundle 可以复用已有缓存。微信小游戏跨进程复用取决于打包时的缓存设置和真机缓存命中。保留旧版本清单及其 Bundle，可让已启动的客户端继续读取旧版本。

### 在编辑器验证本地资源包

在 **GameNetty → YooAsset** 菜单中使用以下命令。

| 菜单 | 用途 |
| --- | --- |
| **Build Local Bundles** | 为编辑器所在系统构建 Standalone Bundle，校验当前客户端所需的配置和场景地址、文件大小及 Bundle 哈希，并记住校验通过的版本。 |
| **Build and Play Local Bundles** | 构建、校验并打开 `main.unity` 进入 Play。 |
| **Play Last Local Bundles** | 校验上次记录的本地包。旧清单缺少当前配置或文件校验失败时自动重建，然后进入 Play。 |
| **Use Local Bundles in Editor** | 勾选后，普通 Play 会先检查上次包的清单。清单不兼容时会列出缺失的资源，并提示使用 **Build and Play Local Bundles**。取消勾选后恢复工程资源模拟模式。两条本地 Play 命令可以单次使用实包。 |

Windows 资源包位于 `Unity/Library/GameNetty/LocalBundles/StandaloneWindows64/GameNetty/<版本>`。控制台显示 `YooAsset 已加载本地资源包`、版本和目录后，可点击「进入营地」验证游戏场景、地图、UI 和动画。资源读取走本地，登录和玩法数据仍走当前配置的 GameNetty 服务器。
