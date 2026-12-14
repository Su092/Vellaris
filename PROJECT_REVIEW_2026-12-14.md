# S 游戏工程现状与渐进重构方案

**2026-12-14 · 静态审查 · 仅供评审**　基于本地工作区，Git 基线为 `main` 的 `9281c2e`，包含未提交和未跟踪文件。只看该提交会漏掉当前的配置表、部分服务及程序集定义。

**建议先打通改表到游戏生效的全过程，再拆分战斗会话，最后依据实测优化。** 当前已经有 12 张 TSV、独立的规则程序集、通用服务和帧诊断工具。最容易造成维护事故的地方是同一数值有两个来源、同一操作经过不同路径，以及文档把部分迁移写成了全部完成。

| 如果准备做这件事 | 先看这里 |
|---|---|
| 熟悉主流程、定位代码 | [工程地图](#overview) |
| 修改策划数值、检查改表是否生效 | [TSV 表清单与迁移](#balance) |
| 新增功能、找可复用方法 | [通用入口登记与约束](#registry) |
| 拆大类、调整程序集 | [模块边界和拆分步骤](#design) |
| 排查卡顿、判断优化收益 | [性能验证](#perf) |
| 排期、验收、回滚 | [实施顺序](#delivery) |

<a id="overview"></a>
## 1. 工程地图

这是一个以局内构筑、成长和竞技场生存为主的 Unity 3D 游戏。常规流程为开始菜单 → 开始房间 → Map01 → 胜负结算 → 开始房间。房间支持水晶球交互、昼夜衔接与传送。进入地图后，玩家通过拾取、升级选择、精英宝箱、商店和升级台调整构筑。Map01 默认第 480 秒发出 Boss 出场请求，击败 Boss 获胜，生命归零失败。倒计时结束本身不代表胜利。试炼使用预设开局，练习模式另有初始化分支。

- [Unity 版本](ProjectSettings/ProjectVersion.txt) 为 6000.6.4f1，[包清单](Packages/manifest.json) 使用 uGUI 2.6.0。[构建设置](ProjectSettings/EditorBuildSettings.asset) 启用菜单、房间、Map01 三个场景，WalkTest 未启用。操作和美术说明见 [README](README.md)。
- 统计范围为 [Assets/_Game/Scripts](Assets/_Game/Scripts) 下全部 C# 文件，共 **140 个文件、20,532 个物理行**，含注释和空行。下文脚本相对路径从此处起算。

| 目录 | 文件 / 行数 | 当前职责与优先阅读入口 |
|---|---:|---|
| Core | 19 / 2,207 | [RunState](Assets/_Game/Scripts/Core/RunState.cs) 组织成长、背包和经济。`RunDirector`、`GunRuntime` 对外保留旧调用方式，具体规则已有独立实现 |
| Application | 8 / 1,294 | 状态切换、实体登记、结算统计、状态与特殊效果。部分服务仍直接引用场景对象和 UI |
| Battle | 34 / 5,036 | [BattleSession](Assets/_Game/Scripts/Battle/BattleSession.cs) 装配一局，协调输入、世界交互和奖励。`BattleEnemy` 承担模型、动画、移动和生命周期 |
| Infrastructure | 8 / 631 | 配置启动、资源目录、物理查询、池、调度、输入和场景跳转 |
| UI | 36 / 5,018 | 菜单、HUD、暂停、商店、升级、结算。`BattleItemChoiceView` 还提供配件图标等公共资源 |
| World | 12 / 2,208 | 地图边界、草地、昼夜、墨迹、菜单和房间环境 |
| Player | 1 / 109 | `LandscapeWalkTest` 同时参与正式游戏的移动和视角输入，不能按文件名当作闲置测试删除 |
| Editor | 22 / 4,029 | 配置构建、资源导入、界面生成、流程检查和性能诊断。文件数不等于测试数 |

**读代码时应追踪三条调用链。**

1. `StartMenuPlay`、`StartRoomPortal` 经 `SceneFlowService` 进入地图。`BattleSession.Awake` 创建本局状态、服务、对象池、HUD 并绑定场景。`OnDestroy` 退订事件、清空调度、释放资源及恢复时间与光标。
2. `BattleSession.Update` 优先处理菜单输入，再处理世界交互。交互可能切换界面，随后必须重新判断 `Playing`。`LateUpdate` 仍有依赖当帧视角的逻辑，`BattleCrowd.FixedUpdate` 使用物理时步。拆分时保持时序。
3. `Collect → RunState.AddXp → BeginReward → Choose → FinishReward` 处理连续升级。宝箱可能同时产生升级奖励，需先完成宝箱选择，再消费待选次数。商店库存归属世界中的具体商店，离开界面不应重置库存。

**证据边界**　本次只做文件与调用点核对。已有 [项目总结](PROJECT_SUMMARY.md)、[重构计划](PROJECT_REFACTOR_PLAN.md)、[入口登记表](COMMON_FUNCTION_REGISTRY.md) 和 [表结构草案](TSV_SCHEMA_PLAN.md) 均保留。已有材料中对进度的描述需结合当前代码判断，例如登记表写有全量验收通过，本文未复现该结果。建议以后由项目总结负责导航、登记表负责入口、TSV 表头与校验器负责字段契约，计划只记录未完成工作。本文为本次评审快照。

<a id="balance"></a>
## 2. TSV 如何成为数值的唯一来源

### 2.1 现有表与静态核对

[配置目录](Assets/_Game/Resources/Balance) 已包含下列 12 张源表。本次解码 [BalanceCatalog.asset](Assets/_Game/Resources/Balance/BalanceCatalog.asset) 中对应的字符串，与源表按字符比较，**12/12 一致**。按下列键检查未发现重复，逐行检查了配件文案键、对应三级数据、特殊参数引用、试炼引用和槽数，均未发现缺项。此结果只描述文件层面，不代表所有字段都会影响游戏。

| TSV 源表 | 行 × 列，不含表头 | 键 | 职责与主要消费位置 |
|---|---:|---|---|
| [Player](Assets/_Game/Resources/Balance/Player.tsv) | 1 × 10 | id，当前单行 | 玩家基础值 → `PlayerDef`、移动控制。拾取半径待接线 |
| [EconomyAndWorld](Assets/_Game/Resources/Balance/EconomyAndWorld.tsv) | 1 × 39 | id，当前单行 | 成长、背包、奖励、交易、世界事件 → `RunState`、`BattleWorldRewards` |
| [SpawnRules](Assets/_Game/Resources/Balance/SpawnRules.tsv) | 1 × 17 | mapId | 地图节奏与试炼参数 → `WaveTimeline` 等，部分仍取场景值 |
| [Enemies](Assets/_Game/Resources/Balance/Enemies.tsv) | 17 × 19 | id | 原型与模型覆盖 → `EnemyRegistry`、`BattleEnemy`。同一模型可分普通与 Boss 版本 |
| [Statuses](Assets/_Game/Resources/Balance/Statuses.tsv) | 4 × 6 | id | 状态时长、间隔、层数 → `EnemyStatusController` |
| [Parts](Assets/_Game/Resources/Balance/Parts.tsv) | 41 × 12 | id，legacyEnumId 唯一 | 配件身份、资格、作用域和资源键 → `Parts`、`RewardRoller`。40 项进入奖励池 |
| [PartsText](Assets/_Game/Resources/Balance/PartsText.tsv) | 41 × 4 | id | 由 `Parts.textKey` 关联，提供标签和等级文案 → `PartVisualLibrary` |
| [PartEffects](Assets/_Game/Resources/Balance/PartEffects.tsv) | 96 × 32 | id + level | 32 项 × 3 级，供 `LoadoutCompiler` 读取 |
| [Weapons](Assets/_Game/Resources/Balance/Weapons.tsv) | 6 × 11 | id | 构筑基础定义和显示名 → `GunStats.For`、暂停页。5 项启用，保留停用行 |
| [Ammo](Assets/_Game/Resources/Balance/Ammo.tsv) | 27 × 10 | id + level | 9 项 × 3 级，关联 `Parts` 与可选 `specialParamId` |
| [SpecialAmmo](Assets/_Game/Resources/Balance/SpecialAmmo.tsv) | 17 × 9 | id | 特殊效果参数，存在直接按 ID 查询和外键查询两种用法 |
| [Trials](Assets/_Game/Resources/Balance/Trials.tsv) | 7 × 7 | id | 试炼预设 → `TrialLoadout.All`。`slotParts` 顺序有意义，保留原行序与槽位顺序 |

### 2.2 优先消除“改表不生效”

| 表字段及当前值 | 现行读取路径 | 拟切换方式与验证 |
|---|---|---|
| `Player.pickupRadius` = 1.65 | [FloatingBattlePickup](Assets/_Game/Scripts/Battle/FloatingBattlePickup.cs) 读 `Session.pickupRadius`，Map01 也存了 1.65 | 开局一次性从表填入兼容字段。验证临界距离内外、满生命、暂停后恢复 |
| `EconomyAndWorld.normalHeartChance` = 0.005 | `BattleSession.RollHeartDrop` 读序列化字段 `normalHeartDropChance`，精英保底则读表 | 统一开局绑定。保留保底短路和随机调用次数，覆盖概率 0、1 和默认值 |
| 同表 `chestOpenXp` = 120 | [BattleWorldRewards.Tick](Assets/_Game/Scripts/Battle/BattleWorldRewards.cs) 在开箱动画结束后传入 `chestExperience`，Map01 存 120 | 绑定配置，仍在动画完成时发放一次。核对跨级、待选数与水点 |
| 同表 `shopSpawnInterval` = 150 秒 | `BattleWorldRewards` 使用 `shopInterval`，脚本默认 150 | 绑定配置。保留放置失败时回退 1 秒计时的行为，检查暂停不推进 |
| `SpawnRules` 的数量、上限、间隔、时间节点、远近半径 | [WaveTimeline](Assets/_Game/Scripts/Core/Domain/Spawning/WaveTimeline.cs) 使用 `session.waves` 传入的规则，又按固定 `Map01` 取倍率。`EnemyRegistry` 读场景半径，`BattleHudView` 读 `game.waves.bossAt` | 启动传入地图 ID，填充同一份本局 `SpawnRules` 后再创建导演。导演、登记器、HUD 和角色使用同一地图数据，核对首个事件、倒计时与实际请求帧 |
| `chestPartOffers` = 4、`chestMaxQuota` = 2 | `RollChest` 读配置，`ChestSelected` 固定 5 格，额外选项访问 `Offers.Length` 下标 | 先限制为已验收布局。后续按实际候选数加一分配，联测空池、配额、满包、取消替换与多分辨率，再开放改列 |
| `Parts.iconKey`、资源键、`behaviorId` 等 | 存在读入或校验逻辑，资源仍有 `iconBindings`、`ContentCatalog` 和按类型分支 | 逐列登记为“驱动 / 仅校验 / 预留”。资源键先做编辑器映射核对，未证明能改变行为的列不对策划承诺可调 |

当前 [Map01 场景](Assets/_Game/Res/Scene/Arena/Arena_Scene_Map01.unity) 的波次字段与表内对应值相同。**相等会掩盖读取路径问题。** 迁移先输出场景值、表值、实际采用值和来源。差异逐项确认，保留确有用途的练习或测试覆盖。正式局只读已验证的表版本，不在每帧反复覆盖字段。

### 2.3 配置导入、生成和发布

**当前链路。** [TsvTable.Parse](Assets/_Game/Scripts/Core/Domain/Balance/TsvTableReader.cs) 负责文本解析，[BalanceDatabase](Assets/_Game/Scripts/Core/Domain/Balance/BalanceDatabase.cs) 建索引，[BalanceValidator](Assets/_Game/Scripts/Core/Domain/Balance/BalanceValidator.cs) 检查部分范围和引用。编辑器导入 TSV 时 [BalanceCatalogBuilder](Assets/_Game/Scripts/Editor/Balance/BalanceCatalogBuilder.cs) 重载目录数据。手动菜单 `Tools/Balance/Validate & Build Balance Catalog` 另行保存资产。

[UnityBalanceBootstrap](Assets/_Game/Scripts/Infrastructure/Balance/UnityBalanceBootstrap.cs) 启动时优先加载已有资产，并调用 `BuildDatabase(validate: false)`。缺少可用资产时才走 Resources 文本或目录路径。资产保存的是 12 段 TSV 字符串，启动仍需解析。当前仅导入新表就可能出现编辑器预览新值、重新进游戏却读取旧资产的情况。`BalanceParityCheck.Run` 开头会重建资产，无法证明执行前的资产已经同步。

**目标流程。**

1. **源文件**　只维护 UTF-8 TSV，首行为字段名，Tab 分列，小数点用 `.`，布尔值用 `true/false`。列表仅在指定列用 `|`，不在单元格放制表符或换行。保留 `-` 等字段约定。动画、材质和预制体引用由 Unity 维护。算法、边界保护、渲染常量留在实现层。
2. **唯一清单**　从一处表定义提供表名、键、必填列、类型、单位、范围、外键、消费方和版本。目录读取、Resources 读取和构建器复用同一清单。`BalanceDatabase.FromBundle` 继续作为建库入口，逐表抽出解析函数，避免再建一套读表器。
3. **先校验后写入**　在内存中构建候选库。先检查单行表恰好一条、试炼 ID 唯一、枚举值在数组范围内、文案和特殊参数外键、模型覆盖键、时间区间和概率、商店非负价格、候选数不超过奖池及界面容量。报错包含表、行、列、主键、原值和约束。全通过才替换资产，失败保留旧资产且阻止发布。
4. **发布一致性**　按固定文件名顺序，统一 BOM 和换行后，对文件名、内容及结构版本计算摘要，保留行序。导入、删除、移动都标记过期。构建前先只读比对源表和生成物，差异必须可见。重建后再比对，并由发布包启动测试核对版本。若启动实测有压力，再考虑生成强类型快照和去除包内冗余文本。
5. **局内一致性**　装配时获取一次 `IGameDataCatalog`，本局和界面共享这一版本。迁移期限制运行中替换 `GameDataCatalog.Current`，避免静态访问和缓存并存时混用版本。编辑器预览可主动重载，新局才应用新版。保留旧版本源表及对应生成物用于成对回退。
6. **文案一致性**　[配件文案清单.csv](Assets/_Game/Resources/配件文案清单.csv) 仍被一致性检查读取，迁移期作为只读历史样本。`PartsText` 中手填的等级数字可能与数值表分离。逐条将可推导数字改为受限字段占位，固定百分比、舍入和本地化规则。用旧样本验证等价后，将刻意修改的文案按确认后的版本更新预期，避免维护两份生产数据。

**改表实例。** 以商店刷新费为首个完整用例。在隔离测试数据里将 `EconomyAndWorld.tsv` 的 `DefaultArena.shopRefreshCost` 从 8 改为 9，其余列不变。生成前应能检测到旧资产。生成后新局界面显示 9，余额 8 不得刷新或扣费，余额 9 且有未售商品时成功一次、余额归零、已售格保持不变。恢复原表和生成物，再验默认 8。这个用例能同时检查配置源、打包、显示和业务提交，**本次没有实际改表**。

<a id="registry"></a>
## 3. 通用入口登记与约束

沿用 [COMMON_FUNCTION_REGISTRY.md](COMMON_FUNCTION_REGISTRY.md) 的功能 ID。下表给出调用方应选择的方法和现状修订建议，后续并回该表统一维护。每一项业务动作只有一个权威实现。界面入口负责状态与反馈，领域方法负责规则。兼容方法只转发，不允许两边各算一次。表中“拟增”表示当前尚无该方法。

| 功能 ID | 调用入口 | 调用边界与待办 |
|---|---|---|
| `data.balance_query` | `GameDataCatalog.Current` → `IGameDataCatalog` | 仅启动与旧门面读全局，新模块接收本局只读目录。禁止各面板读文件 |
| `data.part_text` | `PartVisualLibrary.GetInfo(part, level)` | 显示统一走此处，强调样式用 `GetHighlightedDescription`。`BattleItemChoiceView.GetInfo` 仅转发 |
| `content.asset_resolve` | `ContentCatalog.EnsureLoaded`、`GetRoundCore`、`TryGetSpecialMesh` | 同类资源集中解析。加载页图集仍在 `SceneLoadingView` 加载，单独登记生命周期 |
| `inventory.mutate` | 界面移动用 `BattleSession.MovePart`，查询用 `RunState.At` | 成功后刷新一次。丢弃现由升级台直调 `RunState.Discard`，拟增 `BattleSession.DiscardPart` 做状态检查再转发 |
| `inventory.fusion` | `ItemFusion.CanMerge` | 预览复用判定，真正合并只由 `InventoryGrid.Move` 执行。失败恢复原格 |
| `inventory.transfer_gun` | `RunState.Overflow`、`RunState.TransferRack` | 容量预判和正式转移分开，替换界面不搬数组 |
| `reward.roll_offers` | 普通 `RunState.Roll`，宝箱 `RunState.RollChest` | 共用 `RewardRoller`。保留随机序列、首选池顺序及去重策略 |
| `reward.grant_commit` | `BattleSession.Choose`、`ConfirmChest` | 等级奖励走 `TakeReward`，其他入包走 `StoreReward`。跳过只消耗对应的待选次数 |
| `shop.transaction` | 购买 `BattleSession.BuyMerchandise`，刷新拟增 `BattleSession.RefreshShop` | [ShopView.Restock](Assets/_Game/Scripts/UI/ShopView.cs) 目前直接访问库存。两者最终分别调用 `ShopStock.Buy`、`Refresh`，扣款只在领域内执行 |
| `wave.director_tick` | `RunDirector.Tick` | `WaveTimeline` 独占进度计算。界面展示同一终点，禁止另起倒计时 |
| `enemy.spawn_registry` | `EnemyRegistry.TrySpawn`、`NotifyDied`、`Retire` | 区分死亡通知与回收，禁止在 HUD 另算存活总数 |
| `world.site_placement` | `BattleWorldRewards.Tick` | 世界交互统一选中目标，保留距离、遮挡和同时可交互时的顺序 |
| `combat.apply_hit`、`combat.damage_ledger` | `CombatResolver.ApplyContact`、`ApplySecondaryHit`，统计用 `DamageLedger.Record`、`GetDamage` | 各类事件复用已有结算。持续效果归属使用 `RecordPlagueTick`，结算页只读 |
| `pool.spawn`、`pool.release` | `BattleObjectFactory` 对应池的 `Get/Release` 或成对的 `Acquire…/Release…` | 按持有者归还。角色由 `EnemyRegistry` 管，墨迹已有独立池。登记例外，避免二次回收 |
| `vfx.transient_play` | `BattleObjectFactory.CreateTransientLine`、`ReleaseTransient` | 短期对象与租用对象分别管理。高频线条沿用 `AcquirePooledLine/ReleasePooledLine` |
| `weapon.resolve_rack` | `GunRuntime.Refresh` → `LoadoutCompiler.Compile` | 装配变更提交后统一重算，详情页复用查询结果，禁止复制计算公式 |
| `weapon.trigger_emit` | `GunRuntime.Trigger` | 会话提交当帧输入，状态机推进。界面无需自行推断动作结果 |
| `weapon.reload_switch` | `GunRuntime.StartReload`、`BattleSession.EquipConfigured` | 分别处理运行状态和已持有配置的切换，界面不得自行重建本局实例 |
| `combat.apply_status` | `EnemyStatusController.Apply`、`Tick`、`Reset` | 状态规则由控制器持有，表现读取结果，池化复用前清空旧状态 |
| `time.effect_scheduler` | `BattleScheduler` 的 `Schedule…`、`Tick`、`Clear` | `SpecialAmmo` 已负责驱动，不应在会话中再次推进。保留暂停、结束、销毁语义 |
| `physics.query_nonalloc` | `PhysicsQueryService.OverlapSphere`、`OverlapCapsule`、`RaycastSorted`、`SphereCastSorted` | 用完释放借用缓冲区，不缓存数组。拟补 `OverlapBox`，明确需要完整结果还是满缓冲即视为占用 |
| `battle.screen_state` | `BattleSession.Show` → `BattleStateMachine.TransitionTo` | 外部用 `Pause/Resume` 等业务命令，页面不各自写时间缩放 |
| `scene.flow` | `SceneFlowService.Load(SceneId)`、`Reload(scene)` | `SceneLoadingView` 承接异步展示。保留编辑器直接运行场景的重载路径 |
| `input.frame_snapshot` | `BattleInputSnapshot.Sample` | 部分接入。`LateUpdate`、`UIPointer`、`BattlePlayerView` 仍直接采样，迁移时同帧共享，保留读取时点 |
| `ui.press_feedback` | `UiPressAnimator.TryBegin/Tick/Reset` | 商店已接，其他同类按钮按需复用。关闭时取消未完成回调，防重复提交 |
| `ui.slot_grid_binding` | `BattlePauseView.FitBagSlots`、`Slot.Bind`、`IPartVisualProvider.IconFor/FrameFor` | 升级台已复用。后续迁到独立槽位组件，保留旧的序列化类型过渡 |

**防止再次分叉。** 新需求先查登记表的功能 ID 和调用点。能复用就补用例，只有语义不同才新增入口。每条记录补齐所属模块、调用方、输入输出、失败副作用、生命周期、检查脚本、旧入口和迁移状态。建议在持续集成中先报告新增的 UI 数组写入、业务层直接读表、直接加载场景、重复扣费或绕过池的调用，再对已清理范围设为阻断。白名单限定文件和原因。只有调用点检索、例外记录和回归均通过，才把“部分接入”改为“已切换”。

<a id="design"></a>
## 4. 模块边界和拆分步骤

### 4.1 先理顺调用关系，再调整目录和程序集

[Core/S.Gameplay.Domain.asmdef](Assets/_Game/Scripts/Core/S.Gameplay.Domain.asmdef) 已设置 `noEngineReferences`，覆盖整个 Core。当前 `Core/AssemblyInfo.cs` 仍向默认运行时和编辑器程序集开放内部成员。其余目录主要依赖命名空间和团队约定。`BattleStateMachine` 接收具体 HUD、菜单和会话，`BattleObjectFactory` 创建 Battle 类型，`SceneFlowService` 调用 UI 加载页。直接按目录各建一个程序集会产生反向依赖。

**建议的编译依赖方向**，箭头表示左侧可以依赖右侧。

```text
Unity 场景装配（BattleSession）
  ├─→ UI、Battle、World、Player 适配层 ─→ Application ─→ Core
  └─→ 资源、输入、场景、物理等基础设施 ─→ Application 定义的接口或 Core
Editor 检查与构建 ─→ 被检查的程序集
```

- **Core** 持有配置行、数值计算、库存、成长和波次。只接受必要数据，返回结果。保留 `RunState`、`RunDirector` 等现有门面，先让内部逻辑可用独立数据测试。
- **Application** 编排操作、判断当前状态、决定成功后的动作，依赖小范围的查询和命令接口。需要 `Transform`、`Animator` 或完整场景的代码先留在 Unity 侧。避免为每个类都创建接口或引入全局事件总线。
- **Unity 侧** 负责生命周期、场景引用、资源、物理和渲染。`BattleSession` 保留序列化字段与外部签名，负责装配和按原顺序调用。每个服务由创建者清理，界面关闭后解除订阅。
- **拆程序集的时机**　先在现有程序集内消除反向类型引用。优先抽已无场景依赖的用例，随后把公共 UI 数据类型移出具体视图。每次只移动一组脚本并保留 `.meta`，验证脚本引用、内部可见性和编辑器构建后再继续。暂不要求所有目录独立成程序集。

### 4.2 按业务拆分

| 优先对象 | 现有耦合 | 建议分步处理 | 需要保持的行为 |
|---|---|---|---|
| [BattleSession](Assets/_Game/Scripts/Battle/BattleSession.cs) 758 行 | 同时负责局初始化、操作、奖励选择、替换和收尾 | 先提取本局规则绑定，再把 `BeginReward/Choose/ConfirmChest/FinishReward` 迁到拟建的 `RewardFlow`。把重复三处的持有上限解析收回本局规则。保留原方法转发 | 取消、背包空间预留、连升多级、暂停恢复顺序、奖励只结算一次 |
| [BattleStateMachine](Assets/_Game/Scripts/Application/BattleStateMachine.cs) | 状态决定与具体控件写入在同一方法 | 将“当前状态 + 操作 → 下一状态及副作用”单独测试。Unity 适配器按原顺序更新菜单、光标和时间 | 同状态重入不重复打开结算，退出商店清活动引用，失败页保留生命反馈 |
| [BattleItemChoiceView](Assets/_Game/Scripts/UI/BattleItemChoiceView.cs) 622 行 | 卡片页面持有共享类型和素材，`PartVisualLibrary` 仍返回页面嵌套类型 | 先提取显示数据和只读图标来源，再拆卡片绑定、选择动画。保留预制体字段和旧静态转发 | 卡片、详情、暂停、商店和结算同一配件同级显示一致，按钮回调仅一次 |
| [BattleEnemy](Assets/_Game/Scripts/Battle/BattleEnemy.cs) 517 行 | 生命周期、表现和状态更新相互引用 | 保留已有 `EnemyStatusController` 和 `EnemyRegistry`，先分离模型初始化和复用重置，再整理状态推进，明确死亡通知与动画结束回收的边界 | 同一实例再次使用时清除旧状态、标记、计时器和订阅，夜景和轮廓正常 |
| [BalanceDatabase](Assets/_Game/Scripts/Core/Domain/Balance/BalanceDatabase.cs) 333 行 | 同时做逐列解析、跨表关联和只读索引 | 拆为逐表映射、跨表校验、建立索引三个步骤。保留 `IGameDataCatalog` 及已有数组查询 | 不改变枚举值、空位、等级边界、奖励池排序及模型回退顺序 |

**第一个业务拆分样例为商店刷新。** 界面点击经过现有按压动画后仅发出一次刷新请求。会话核对仍处于该商店且库存有效，调用现有 `ShopStock.Refresh`。库存检查未售状态和余额，保留当前按完整货架长度抽取后仅替换未售格的顺序，成功才扣款。界面只根据返回结果刷新展示。布局、关闭动画和库存规则可分别测试。后续再决定是否需要独立的商店用例类。

<a id="perf"></a>
## 5. 性能验证

**尚无本轮实测结论。** 已存在对象池、缓存、非分配查询、HUD 数值变化检测和帧追踪。以下是按代码路径提出的测量顺序，优化前先确认耗时来源。

| 候选路径 | 先观察什么 | 数据支持后可尝试的最小改动 | 防回退检查 |
|---|---|---|---|
| 配置与首次进图 | 目录解析、`ContentCatalog.EnsureLoaded`、模型首次创建、墨迹预热各耗时与峰值内存 | 分段计时。仅当解析成本显著时引入强类型快照，首次使用尖峰明显时分批预热 | 记录启动和首局总时间，避免把卡顿搬到第一次交互 |
| [BattleCrowd.FixedUpdate](Assets/_Game/Scripts/Battle/BattleCrowd.cs) | 已按左边界排序、提前退出，最密集时最多 6 轮。记录每轮候选对、实际修正数与每帧物理步数 | 先减少重复读取。若候选对过多，再验证空间分区方案且保持稳定处理顺序 | 对齐位置、边界、重叠率和长帧后的恢复，不直接削减迭代次数 |
| [BattleWorldRewards](Assets/_Game/Scripts/Battle/BattleWorldRewards.cs) 与物理查询 | 交互扫描、遮挡查询次数，随机放置失败后网格搜索的单帧峰值，临时缓冲区扩容次数 | 先去重复查询，复用现有 `PhysicsQueryService`。只有能保证同帧结果时才缓存 | 最近目标、遮挡、排序、重入和容量满时的语义一致。`EnemyRegistry` 的 16 格满时判占用，不能直接换成无限扩容 |
| [EnemyInkSplash](Assets/_Game/Scripts/World/EnemyInkSplash.cs) 与 [EliteContours](Assets/_Game/Scripts/Battle/EliteContours.cs) | 密集事件时的贴地采样、网格更新、池未命中，以及全分辨率遮罩和两遍绘制 GPU 耗时 | 已有池和几何数据缓存，优先按峰值调整复用与预热。先定位 CPU 或 GPU 侧开销 | 同一视角截图核对地表贴合、轮廓宽度、遮挡和昼夜颜色，重进地图无持续增长 |
| HUD 与弹窗 | `SyncValues` 已按值更新部分文字，但仍遍历槽位。记录 UI 重建、开关面板分配、监听器数量 | 若数据支持，用槽位版本和选中索引触发局部刷新。逐帧动画仍按原时间源更新 | 快速连点、切换、暂停、分辨率变化下无残影、丢失刷新和重复事件 |

**采样方法。** 复用 [BattleFrameDiagnostics](Assets/_Game/Scripts/Editor/BattleFrameDiagnostics.cs) 的 30 秒录制和 [BattleFrameTrace](Assets/_Game/Scripts/Battle/BattleFrameTrace.cs) 的 `frames.csv`、`engine.csv`。编辑器定位，Windows 同类型构建复核。固定机器、分辨率、帧率设置、画质、版本、路线和负载，分开记录冷启动、普通局、后期密集场景、试炼和频繁开关界面。每组建议至少三轮，保留原始记录。常规开局使用 `Environment.TickCount`，还涉及 Unity 随机源，复测需记录两者并在测试环境注入相同种子及输入，避免把不同负载当成收益。

**评估规则。** 每轮记录帧时间 P50/P95/P99、主线程分配字节、GC 次数、有效的 CPU/GPU 时间、场上对象数，取多轮中位数比较。无效 GPU 样本标记缺失。先用未改版本重复运行确定自然波动，改后超出波动范围的退化须复查。只接受有可重复收益且功能、视觉不变的优化。没有收益就不保留增加复杂度的实现。

<a id="delivery"></a>
## 6. 实施顺序与回归条件

每批单独提交，配置接线、规则变更、性能优化分开评审。**等价迁移期间不调整平衡值，不修改随机调用顺序，不更换场景资源。**

| 批次 | 工作范围 | 通过条件与回滚点 |
|---|---|---|
| 0　冻结基线 | 保存完整工作区快照，纳入未跟踪的依赖及其 `.meta`。记录场景、表摘要、关键界面截图、种子和帧记录 | 同一快照可复现。已有失败单独列明，后续只比较增量，不覆盖当前本地修改 |
| 1　配置可追溯 | 先完成只读版本检查、字段约束和刷新费端到端用例 | 旧资产可被识别，坏表有准确报错，失败不污染有效库。回滚为上一对表和生成物 |
| 2　配置接线 | 拾取半径 → 普通掉落率 → 开箱经验 → 商店间隔 → 地图规则，每项独立切换 | 默认值下全流程等价，隔离改一个字段仅影响预期消费者。出现差异时退回该字段旧绑定 |
| 3　入口与解耦 | 商店刷新、背包丢弃、输入、奖励流程、UI 公共类型依次迁移 | 新调用只走登记入口，旧方法转发，反射检查通过。按单个用例退回委托实现 |
| 4　性能与程序集 | 通过实测选一个热点改动。稳定后单独评审程序集拆分 | 先验证功能和资源绑定，再看性能差异。两类变更独立撤回 |
| 5　清理 | 确认无场景、预制体、反射或外部调用依赖，再移除旧字段及冗余回退，更新登记表 | 保留迁移记录和可恢复版本。历史枚举编号不回收，不重排 |

### 必须保留的兼容点

- [HeartCandyCheck](Assets/_Game/Scripts/Editor/HeartCandyCheck.cs) 用反射和 `SerializedObject` 访问 `normalHeartDropChance`。[DewOrbPlayCheck](Assets/_Game/Scripts/Editor/DewOrbPlayCheck.cs) 改写 `pickupRadius` 和 `waves.bossAt`。[LandscapePaletteCheck](Assets/_Game/Scripts/Editor/LandscapePaletteCheck.cs) 修改波次和半径。第一阶段在初始化时填入旧字段，并让测试可在初始化后覆盖同一对象。测试迁到显式覆盖接口后再移除兼容层。
- [WeaponCyclePlayCheck](Assets/_Game/Scripts/Editor/WeaponCyclePlayCheck.cs) 反射访问 `worldRewards`、`RegisterStation`、`Tick` 等成员。移动有序列化引用的脚本保留 GUID，改名需要字段迁移和场景复查。字段迁移属性无法代替按字符串查找的反射契约。
- `Part` 编号 0–3、15 留空，`LongRange` 仍保留编号 7 且不进奖励池。`BalanceDatabase` 当前按 64 个 ID 位置与 1–3 级建索引，`InventoryGrid` 装备数组长 12。扩容或新增类型需同步评估 UI、序列化、校验和索引，不能只新增表行。

### 每批验收清单

| 范围 | 可复用的检查 | 需补充或人工确认 |
|---|---|---|
| 数据 | [BalanceParityCheck](Assets/_Game/Scripts/Editor/Balance/BalanceParityCheck.cs) 覆盖奖励池文案、组合、试炼和部分成长基线 | 在重建前比对摘要。补缺列、重键、越界、过期资产、多余单行数据和改表生效反例。固定数量和数值断言应与合法调参测试分开 |
| 流程 | `StartMenuFlowCheck`、`BattleHudPlayCheck`、`BattleArenaHudCheck` | 正常开局、试炼后再开普通局、直接运行地图、暂停与恢复、胜负结算与返回、反复重开 |
| 规则 | `DewOrbPlayCheck`、`HeartCandyCheck.Exercise`、`WeaponCyclePlayCheck` | 固定输入核对等级、经验、待选次数、背包顺序、货币、售罄、替换取消、满包拒绝、统计总量和事件顺序 |
| 视觉与性能 | `LandscapePaletteCheck`、`BattleHudFontCheck`、帧诊断 | 同分辨率对照截图，检查昼夜衔接、HUD、中文文案、叠层、光标和加载页。记录性能波动与异常 |

**交付边界**　本轮只新增此 Markdown。未运行 Unity、未执行会重写资产的编辑器构建或验收菜单、未采集性能数据。上述实施步骤和验收项均待后续执行，功能等价需要用基线对照证明。
