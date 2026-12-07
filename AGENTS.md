# GameNetty 项目背景

- 源项目为 `D:\REA\CapybaraGo-Unity`。
- 重写目标为当前 GameNetty 工程，采用 GameNetty 的 Unity 客户端和 .NET 服务端框架。
- 以源项目为依据梳理配置表、资源、界面、玩法代码和游戏框架层。按源项目各模块逐项记录迁移范围和验收结果。
- 《风灯旅记》是此前的 GameNetty 框架验证项目，其验收结果仅代表框架底座的进度。

## UI 开发规则

- 新增或修改 UI 时，固定界面、布局、样式和控件层级使用 Prefab。能在 Prefab 中配置的内容不得在代码中写死或在运行时拼装。
- 优先复用已有 Prefab。多个界面共用的按钮、列表项和状态栏等控件提取为共享 Prefab。
- 代码负责实例化 Prefab、绑定数据、处理交互和切换状态。动态列表按数据实例化条目 Prefab。

## ET 游戏逻辑规则

- 游戏逻辑遵循工程现有的 ET 约定。Entity 和 Component 保存有生命周期的状态，EntitySystem 实现行为，消息处理器从所属场景进入业务逻辑。跨 Fiber 使用现有消息机制，跨异步边界验证 Entity 引用。
- 登录负责建立会话，登录成功后独立读取游戏存档。UI 负责交互与展示，游戏命令、规则与存档分别放在所属的游戏层。
- 游戏层通过现有 ET API 扩展功能，ET 框架保持原样。设计优先考虑职责清晰、简单和便于扩展。

## 配置表

- 使用工程自带的 Luban。冒险源表和类型定义位于 `Config/Excel/AdventureConfig`，通过 `Tools/Luban/GenConfig_Adventure.bat` 更新 C# 读取器和二进制表。
