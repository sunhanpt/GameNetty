# GameNetty 资源管理与热更

版本清单、资源选择和缓存实现见 [YooAsset 版本资源选择与增量更新](../YooAssetVersionAndIncrementalUpdate.md)。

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

主场景 Assets/Scenes/main.unity、登录封面、Router 地址和资源服务器地址随 Player 发布。团结编辑器默认使用模拟模式读取工程资源，可以通过 YooAsset 菜单切换到本地 Bundle。

## 构建和发布

1. 在团结编辑器中切到要发布的平台，执行 **GameNetty → YooAsset → Build Content**。构建产物位于 Unity/Bundles/<平台>/GameNetty/<版本>，同一份资源会复制到 Unity/Assets/StreamingAssets/yoo/GameNetty，供首次构建 Player 使用。各平台分别构建。
2. 构建 Player 前在 GameAssetDelivery.json 配置对应平台的 COS 目录。微信小游戏优先使用 weixinCosRoot，其余平台使用 cosRoot。未配置远程地址时使用内置资源。
3. 后续纯资源更新重新执行 **Build Content**，按下方流程发布该平台的版本目录。客户端下次启动并进入游戏时读取资源版本。原生端按入口标签下载缺少的包，WebGL 和微信小游戏分批异步预加载对应入口的资源。
4. 修改 GameData.json、OfflineJourneyStops.json 或 JourneyEventModels.json 时，资源包和 .NET 服务端需要用同一提交重新构建并一起发布。客户端进程会使用启动后加载的资源版本，已经打开的客户端需要重新启动才能使用新版本。

命令行构建使用团结编辑器的 -executeMethod GameNetty.Editor.GameNettyAssetBuild.Build。可通过环境变量 GAMENETTY_ASSET_VERSION 指定版本，默认使用 UTC 时间生成版本号。

## 腾讯云 COS 直连

微信小游戏的 HTTPS 资源目录已写入 [GameAssetDelivery.json](../../Unity/Assets/Resources/GameAssetDelivery.json)。每个平台使用独立目录。可按需填写提供相同资源的 fallbackCosRoot。

~~~json
{
  "cosRoot": "",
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
| **Build Local Bundles** | 为编辑器所在系统构建 Standalone Bundle，校验清单、文件大小及 Bundle 哈希，并记住校验通过的版本。 |
| **Build and Play Local Bundles** | 构建、校验并打开 `main.unity` 进入 Play。 |
| **Play Last Local Bundles** | 重新校验上次记录的本地包并进入 Play。 |
| **Use Local Bundles in Editor** | 勾选后，普通 Play 使用上次记录的本地包。取消勾选后恢复工程资源模拟模式。两条本地 Play 命令可以单次使用实包。 |

Windows 资源包位于 `Unity/Library/GameNetty/LocalBundles/StandaloneWindows64/GameNetty/<版本>`。控制台显示 `YooAsset 已加载本地资源包`、版本和目录后，可点击「进入营地」验证游戏场景、地图、UI 和动画。资源读取走本地，登录和玩法数据仍走当前配置的 GameNetty 服务器。
