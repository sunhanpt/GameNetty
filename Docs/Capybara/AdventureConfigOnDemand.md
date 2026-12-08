# 冒险策划表按需加载

策划仍在 `Config/Excel/AdventureConfig` 修改配置，`Tools/Luban/GenConfig_Adventure.bat` 一次生成客户端和服务端共享的二进制产物。Luban 负责字段校验和记录编码。索引生成工具在构建时记录原始 Luban 字节的边界，运行时可以定位单条记录。

## 方案

| 环节 | 实现 |
| --- | --- |
| 生成 | 先用 Luban 生成原始二进制和 C# 类型。索引工具按生成类型的字段顺序读取原始产物，将记录原样写入正文文件，同时生成记录 ID、分组、偏移和长度。 |
| 登录 | YooAsset 只准备 `adventureindex.bytes`。登录和读档的请求顺序沿用现有流程。索引提供配置版本、章节索引和挑战选择需要的摘要。 |
| 进入营地 | 准备 `adventuredata.bytes`、离线事件和事件模型配置。首次读取某个章节、地图、怪物或道具时，只将索引指向的那段数据交给 Luban 反序列化。 |
| 挑战和恢复 | 打开挑战页、恢复挑战存档或从 GM 启动挑战时，准备 `adventurechallenges.bytes`。用索引里的模式、赛道、等级和进度筛选候选，只解析实际展示或进入的挑战记录。 |
| 缓存 | 每个目录实例缓存已解析记录。服务端的目录由进程共享，同一行首次解码时有并发保护。客户端通过 YooAsset 缓存已准备的 Bundle。 |

索引和两份正文各自打成独立的 YooAsset Bundle。正文按 Bundle 下载，首次访问记录时从内存中的二进制片段解码。挑战正文中的波次属于单条挑战记录。界面显式遍历整张表时，仍会逐条解析所遍历的记录。地图表现用的 `landprofiles.bytes` 沿用原有单独加载方式。

本工程的冒险配置源把多张逻辑表放在 Luban 单例 `AdventureRules` 的嵌套数组中。Luban 的 `bin-offset` 面向表的顶层记录，本工程把这套索引方法应用到了嵌套记录。FlatBuffers 的有序键查询也采用先根据键找记录的思路。资源交付按访问时机拆分，参考 Addressables 的 Bundle 粒度管理。 [Luban 数据导出](https://www.datable.cn/docs/3.x/manual/commandtools) · [FlatBuffers C#](https://flatbuffers.dev/languages/c_sharp/) · [Unity Addressables Bundle 配置](https://docs.unity3d.com/Packages/com.unity.addressables@1.21/api/UnityEditor.AddressableAssets.Settings.GroupSchemas.BundledAssetGroupSchema.BundleMode.html)

## 当前产物体积

| 文件 | 原始字节 | 使用时机 |
| --- | ---: | --- |
| `adventureindex.bytes` | 623,803 | 登录前 |
| `adventuredata.bytes` | 1,072,876 | 进入营地 |
| `adventurechallenges.bytes` | 2,017,716 | 打开或恢复挑战 |
| `offlinestops.bytes` 和 `eventmodels.bytes` | 13,591 | 进入营地 |

旧合并正文为 3,090,121 字节。新版登录阶段处理约五分之一的原始配置字节，普通营地延后读取约 2 MB 的挑战正文。体积是打包前的数据，微信实际下载量取决于 Bundle 压缩和本地缓存。

## 调整冒险数值

在 `Config/Excel/AdventureConfig/GameData.json` 编辑 `campBalance`（营地解锁、体力、消耗和活跃奖励）、`journeyBalance`（旅途事件收益和技能选项）、`battleBalance`（伤害、状态持续回合和挑战系数）。字段类型和枚举见同目录的 `AdventureConfig.xml`。

### 战斗技能怎么配

- `battleSkillRules` 的 `id` 对应构筑条目的 `skillId`。选择 `Round`（回合开始，持续伤害之后）、`Hit`（普攻及连击结算之后）、`Rage`（怒气斩之后）或 `Counter`（反击之后）。冷却按战斗回合计算，0 表示仅在 `firstRound` 当回合有机会触发。每次满足条件时判定一次概率，同一次激活的所有步骤共用该结果。
- `steps` 从前往后结算。每步的 `effectId` 指向 `battleEffects` 中可复用的定义，`count` 是该步骤的基础次数。`Enemy` 优先打触发事件的目标，目标倒下后转向首个存活敌人。`AllEnemies` 每次依敌人列表顺序作用于全体存活敌人。`Self` 作用于英雄。
- `battleEffects.magnitude` 的单位随效果变化。直接伤害按扣防后的攻击力百分比计算，治疗与护盾取最大生命百分比，怒气取点数。中毒与流血的倍率按持续回合均摊，每回合伤害取整；再次施加时，已有的同类持续伤害保留原剩余回合。
- 例如配置 `"steps":[{"effectId":2,"target":"AllEnemies","count":1},{"effectId":10,"target":"Self","count":1}]`，一次激活会先对全体敌人施放火焰，再给自己施加 5% 最大生命的护盾。如果只有这个技能的盾量要调大，新增护盾效果记录并改它的引用即可。修改共享效果会影响所有引用它的技能。
- 配表生成时检查效果引用、目标与类型的搭配、持续回合及空步骤。结算复用现有的属性、战斗随机数和战报；客户端按 `RoundPlayback.actions` 的顺序播放表现。

## 发布和兼容

1. 运行 `Tools/Luban/GenConfig_Adventure.bat`，从同一批产物构建服务端与目标平台的 YooAsset 资源包。
2. 切换到 GNAI3 时，配套发布小游戏客户端、服务端镜像和含新索引的 YooAsset 清单。普通策划数据修改沿用现有 COS 资源发布流程。新增字段或改变编码时，配套构建对应的客户端和服务端。
3. 先发布该版本引用的文件，确认客户端与运行中服务端使用同一批规则数据，再切换 YooAsset 的版本指针。

GNAI3 索引依次写入格式标识、登录使用的配置版本和表目录。打表工具根据三份 Luban 玩法二进制生成配置版本。客户端和服务端在首次访问正文时直接加载字节，解码每条记录时检查偏移、长度和实际消耗的字节数。

发布和回滚使用同一次成功打表的整套产物，禁止跨批次拼接索引与正文。YooAsset 仍可复用当前清单引用的相同内容 Bundle。

## 验证

- 执行 `dotnet run --project Tools/CapybaraSmoke -- --catalog`，验证全部章节及挑战的进入、推进和读档。
- Windows 使用本地包测试。微信开发者工具中清空资源缓存后观察 Network，依次查看登录、营地和挑战三处发出的 Bundle 请求。在有挑战存档的账号上检查恢复流程。
