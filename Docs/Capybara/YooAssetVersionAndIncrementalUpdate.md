# YooAsset 版本资源选择与增量更新

适用范围为 GameNetty 当前的 YooAsset 2.3.16、团结 1.6.3 和微信小游戏 COS 发布流程。

**一个资源版本对应一份完整清单。** 构建时决定清单包含哪些资源，运行时选择一份清单，再决定本次需要准备哪些 Bundle。增量下载以完整 Bundle 为单位，内容相同且仍有有效缓存的 Bundle 可以复用。

## 1. 怎样指定某个版本需要的资源

| 要做的事 | 设置入口 | 实际作用 |
| --- | --- | --- |
| 决定版本里有哪些资源 | 收集器的 Package、Group、Collector 和筛选规则 | 确定主资源集合，构建时同时处理依赖 |
| 控制改一个资源会影响哪些文件 | Collector 的 Pack Rule | 决定资源及依赖如何装入 Bundle |
| 决定部分资源何时准备 | AssetTags 和运行时加载逻辑 | 决定预下载范围、预加载顺序或按需加载时机 |
| 决定 Player 内置哪些 Bundle | `BuildinFileCopyOption` 和 `BuildinFileCopyParams` | 控制拷贝到 StreamingAssets 的范围 |
| 发布某份已构建清单 | `PackageVersion`、COS 的 `GameNetty.version` | 标识版本产物并决定现有客户端默认发现哪版 |
| 让某个客户端固定使用指定版本 | `UpdatePackageManifestAsync(version)` | 在已初始化的包中加载指定版本的清单 |

### 构建规则决定版本资源集合

GameNetty 在 [AssetBundleCollectorSetting.asset](../../Unity/Assets/Editor/GameNettyAssets/AssetBundleCollectorSetting.asset) 中配置 `GameNetty` 包。[GameAssetRules.cs](../../Unity/Assets/Editor/GameNettyAssets/GameAssetRules.cs) 将 `Assets/HotUpdate` 下资源转换为可加载地址，例如：

| 资源内容 | 地址示例 | 当前收集或打包规则 |
| --- | --- | --- |
| 旅程场景 | `Scenes/Adventure` | `scene` 标签，独立打包 |
| 营地 UI | `UI/Parts/CampDialogs` | `journey;ui` 标签，按目录打包 |
| 玩法规则 | `Config/GameData` | `journey;rules` 标签，三份旅程规则表同包 |
| 地图及 Spine | `Map/10201`、`EnemyRigs/<模型ID>/Skeleton` | 地图按图块或子目录打包，敌人骨骼及图集按模型归包 |
| 框架演示 | `Adventure/Scout` | `demo` 标签，按目录打包 |

计划让某资源从 v2 开始可用时，在 v2 的构建源和收集规则中纳入它，确认地址及依赖，再构建一个新版本。删除 v2 中的主资源入口时，还要检查剩余资源是否把它作为依赖引用。若仍被引用，相应内容可能继续进入某个 Bundle。收集规则的修改作用于之后生成的清单，已经归档的 v1 清单仍描述 v1。

资源版本可以通过 `GAMENETTY_ASSET_VERSION` 指定，命令行发布也可使用 `Release-GameAssets.ps1 -Version <版本>`。每次资源内容变化使用新的版本号。微信和 Standalone 使用各自平台的构建产物。团结 1.6 微信子平台的本地输出形如 `Unity/Bundles/MiniGame/GameNetty/<版本>`，COS 使用 `gamenetty/WeixinMiniGame/` 前缀。[项目发布流程](YooAsset.md) · [团结 1.6 小游戏构建配置](https://docs.unity.cn/cn/tuanjiemanual/1.6/Manual/BuildSettingsMiniGame.html)

GameNetty 的发布构建目前使用 `ClearAndCopyAll`，将所有 Bundle 复制到内置资源目录。若以后需要缩小内置资源范围，YooAsset 支持 `ClearAndCopyByTags`，以分号分隔 `BuildinFileCopyParams` 中的标签。这个选项作用于内置拷贝，发布清单仍保有该版收集的完整资源集合。[GameNetty 构建参数](../../Unity/Assets/Editor/GameNettyAssets/GameNettyAssetBuild.cs) · [YooAsset 内置文件拷贝源码](https://github.com/tuyoogame/YooAsset/blob/b1f02049cc707eb6dcffb9106793cbc20051f493/Assets/YooAsset/Editor/AssetBundleBuilder/BuildPipeline/BaseTasks/TaskCopyBuildinFiles.cs)

### 清单将资源地址解析到实际文件

YooAsset 的 `PackageManifest` 包含 `AssetList` 和 `BundleList`。加载地址时，`PackageAsset.BundleID` 指向主 Bundle，`DependBundleIDs` 指向依赖 Bundle。每项 `PackageBundle` 带文件哈希、大小及标签。Bundle ID 是本版清单的索引，跨版本比较使用 `FileHash`。

真实构建 `20261130082838108` 的本地清单包含 **1,414 个资源条目和 419 个 Bundle**。其中 `UI/Parts/CampDialogs` 的记录如下。

| 关系 | 本版 Bundle ID | 逻辑 Bundle 名 | 文件大小 |
| --- | ---: | --- | ---: |
| 主包 | 415 | `assets_hotupdate_ui_parts.bundle` | 68,087 B |
| 依赖 | 389 | `assets_hotupdate_reference.bundle` | 14,939,986 B |
| 依赖 | 414 | `assets_hotupdate_ui.bundle` | 4,457 B |

主包在这次构建中的实际文件是 `e1099ba89f62e5c0b3592cd1dc220d42.bundle`。这个例子也说明了分包粒度对热更体积的影响。若只改主包且两个依赖的内容哈希保持一致，已缓存依赖的设备可以复用它们。若共享参考包也发生变化，它的约 14.25 MiB 就会进入需要准备的范围。[YooAsset 2.3.16 PackageAsset 源码](https://github.com/tuyoogame/YooAsset/blob/b1f02049cc707eb6dcffb9106793cbc20051f493/Assets/YooAsset/Runtime/ResourcePackage/PackageAsset.cs) · [PackageBundle 源码](https://github.com/tuyoogame/YooAsset/blob/b1f02049cc707eb6dcffb9106793cbc20051f493/Assets/YooAsset/Runtime/ResourcePackage/PackageBundle.cs)

### 指定客户端版本和下载范围

- **跟随线上版本**。初始化 ResourcePackage，调用 `RequestPackageVersionAsync()` 获取版本号，再调用 `UpdatePackageManifestAsync(version)`。GameNetty 在本次进程首次进入游戏入口、加载游戏资产之前执行这条链路，进程内会复用初始化结果。重新启动客户端可获取最新入口。
- **固定到某版**。包初始化后，直接把目标版本传给 `UpdatePackageManifestAsync("20261130082838108")`。该平台的资源根目录需能提供该版本清单和其引用的 Bundle。可用于测试、兼容旧客户端或由发布服务指定版本。GameNetty 现有入口采用线上版本指针。
- **按范围准备资源**。`CreateResourceDownloader(max, retry)` 检查当前清单的全部 Bundle。`CreateResourceDownloader(tags, max, retry)` 检查匹配标签的 Bundle，并纳入缺失的无标签 Bundle。构建时，主资源标签会传播给主包和它的依赖包。
- **按地址准备资源**。`CreateBundleDownloader(locations, max, retry)` 根据指定地址收集主包和依赖包。开启 `recursiveDownload` 时，还会把同一主包内其他入口资源所需的依赖纳入检查。最终均由文件系统判断哪些 Bundle 需要下载。

这些调用分别负责选版本和选范围。比如给 v2 固定一个 `journey` 下载计划时，先激活 v2 清单，再按 `journey` 等标签创建下载器。标签筛选作用在当前清单范围内。GameNetty 原生远程模式对旅程使用 `journey`、`scene`，对框架演示使用 `demo`。微信端按入口标签获取资源地址并异步预加载，旅程场景走场景加载接口。[GameAssets.cs](../../Unity/Assets/GameScripts/GameLogic/Capybara/Assets/GameAssets.cs) · [YooAsset PlayModeImpl 源码](https://github.com/tuyoogame/YooAsset/blob/b1f02049cc707eb6dcffb9106793cbc20051f493/Assets/YooAsset/Runtime/ResourcePackage/PlayMode/PlayModeImpl.cs)

以下片段展示已初始化的 **原生远程模式**如何固定版本并下载旅程缺少的文件。指定的清单及 Bundle 需要与当前 Player 平台匹配。微信小游戏按地址异步加载的流程见下节。

```csharp
var update = package.UpdatePackageManifestAsync("20261130082838108");
await update.Task;
if (update.Status != EOperationStatus.Succeed)
    throw new InvalidOperationException(update.Error);

var downloader = package.CreateResourceDownloader(new[] { "journey", "scene" }, 6, 2);
if (downloader.TotalDownloadCount > 0)
{
    downloader.BeginDownload();
    await downloader.Task;
    if (downloader.Status != EOperationStatus.Succeed)
        throw new InvalidOperationException(downloader.Error);
}
```

## 2. 增量更新是怎样算出来的

### 发布端生成完整清单，相同内容复用同一地址

1. 构建器按收集和分包规则输出 Bundle。项目使用 `EFileNameStyle.HashName`，YooAsset 的内建构建流程计算 Bundle 文件 MD5，输出 `<FileHash>.bundle`。
2. 每版都生成 `GameNetty_<版本>.bytes` 和 `GameNetty_<版本>.hash`。二进制清单记录整版映射，校验文件供客户端检查清单。构建目录中的同名 `.json` 是便于分析的清单，`.report` 用于本地检查及发布脚本。
3. 发布保持同一平台的 COS URL 前缀。脚本上传 Bundle、二进制清单和校验文件，确认可读后才写入固定名称 `GameNetty.version`。哈希命名的 Bundle 可长缓存，版本指针使用禁止缓存的响应头。
4. 上一版清单和仍被旧版引用的 Bundle 要保留，供已经进入游戏的客户端继续加载。若要回滚，可将版本指针指向仍完整保留的旧版本，同时检查该版本玩法配置与服务器兼容。

当前 [Publish-GameAssetsToCos.ps1](../../Publish-GameAssetsToCos.ps1) 会逐个调用 COSCLI `cp` 上传本次报告中的 Bundle。COS 上传流量和客户端下载流量分别计算。若后续要做上传去重，COSCLI 的 `sync` 提供了基于同名对象 CRC64 的跳过能力，发布顺序仍需保证新版对象先就绪、版本指针最后写入。[YooAsset 内建 Bundle 哈希构建源码](https://github.com/tuyoogame/YooAsset/blob/b1f02049cc707eb6dcffb9106793cbc20051f493/Assets/YooAsset/Editor/AssetBundleBuilder/BuildPipeline/BuiltinBuildPipeline/BuildTasks/TaskUpdateBundleInfo_BBP.cs) · [腾讯云 COSCLI sync](https://cloud.tencent.com/document/product/436/63670)

### 客户端按当前清单及有效缓存补齐文件

可以把本次需要传输的文件理解为：

```text
待传输 Bundle = 本次入口所需的主包和依赖包 − 已有可用的同哈希 Bundle
```

| 新版清单中的情况 | 客户端行为 |
| --- | --- |
| 旧版和新版都使用 A，A 的缓存有效 | 复用 A |
| B 的内容变化，改为新哈希 D | 下载完整的 D |
| 新增 E | 在需要 E 时下载它 |
| 旧版 C 已从新版资源范围移除 | 本次按新版加载时无需 C |

清单是整版快照，所以客户端可以从 v1 直接读取 v3 清单，补齐 v3 所需 Bundle。下载量和设备实际缓存有关，冷启动设备、只加载过部分资源的设备和已经缓存完整旧版的设备，待传输集合可能不同。

| 运行方式 | GameNetty 的实现 |
| --- | --- |
| 原生远程模式 | YooAsset 在内置和缓存文件系统中定位 Bundle。缓存以 `BundleGUID` 即 `FileHash` 标识。下载器遍历所选范围，按 `NeedDownload()` 过滤已存在的 Bundle |
| 微信小游戏 | 当前使用 `WebPlayMode`。YooAsset 根据清单中的带哈希文件名请求对象，并将 `FileHash` 转为 `Hash128` 传给启用缓存的 `DownloadHandlerAssetBundle`。跨启动的实际网络流量取决于微信持久缓存或宿主缓存是否命中 |

团结的微信资源缓存文档说明，微信下载缓存会检查请求 URL 是否匹配导出时配置的 **Bundle Path Identifier**。需要让匹配覆盖内容寻址的 Bundle URL，并保留固定版本入口的及时刷新能力。项目已启用 WebGL 数据缓存，微信导出配置及真机跨启动的缓存命中仍需单独验证。开发工具里出现同一个请求 URL 时，可以结合实际传输量区分公网下载和缓存读取。[团结 1.6 微信资源缓存](https://docs.unity.cn/cn/tuanjiemanual/1.6/Manual/WechatHttpCache.html) · [YooAsset Web 请求源码](https://github.com/tuyoogame/YooAsset/blob/b1f02049cc707eb6dcffb9106793cbc20051f493/Assets/YooAsset/Runtime/DownloadSystem/Operation/Internal/UnityAssetBundleRequestOperation.cs)

## 3. 怎样提前看到新版新增或变更的 Bundle

在同一构建平台、同一包、同一 COS 前缀下，用两次构建的 `.json` 清单按文件哈希比较。下面的 PowerShell 函数只读本地文件，会列出第二版相对第一版新增的哈希，并统计这些 Bundle 的总大小。

```powershell
function Compare-YooAssetManifest($oldPath, $newPath) {
    $old = Get-Content -LiteralPath $oldPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $new = Get-Content -LiteralPath $newPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($old.PackageName -ne $new.PackageName) {
        throw '请选择同一个 YooAsset 包的两版清单。'
    }

    $oldHashes = @{}
    foreach ($bundle in $old.BundleList) {
        $oldHashes[$bundle.FileHash] = $true
    }
    $changed = @($new.BundleList | Where-Object {
        -not $oldHashes.ContainsKey($_.FileHash)
    })

    [pscustomobject]@{
        From      = $old.PackageVersion
        To        = $new.PackageVersion
        Bundles   = $changed.Count
        SizeMiB   = [math]::Round(
            [double](($changed | Measure-Object -Property FileSize -Sum).Sum) / 1MB, 2)
    }
    $changed | Select-Object BundleName, FileHash, FileSize
}
```

调用时分别传入两版的 `GameNetty_<版本>.json` 路径。输出表示新版新增或变化的内容集合，可作为完整旧版缓存下的资源差异基线。验证微信实际流量时，在同一设备先加载旧版目标入口，发布新版后完整退出并重进相同入口，观察变更 Bundle 和未变更 Bundle 的公网传输。当前工作区可用于举例的真实微信构建只有上述一版，两版差异和真机缓存表现待后续构建后验证。

发布玩法规则时，先用 [GenConfig_Adventure.bat](../../Tools/Luban/GenConfig_Adventure.bat) 生成 Luban 规则。客户端资源包和 [服务端内嵌规则](../../Server/CapybaraRules/CapybaraRules.csproj) 使用同一份二进制数据。
