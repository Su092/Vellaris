# 代码结构、性能优化与模块化渐进重构方案（Project Refactor Plan）

> **文档状态**：可执行架构与重构方案（本阶段**仅输出方案，不修改任何现有代码、场景或资源**）  
> **关联文档**：  
> - 项目现状全景总结：[PROJECT_SUMMARY.md](PROJECT_SUMMARY.md)  
> - 通用功能唯一入口登记表：[COMMON_FUNCTION_REGISTRY.md](COMMON_FUNCTION_REGISTRY.md)  
> - 12 表 TSV 配置驱动设计：[TSV_SCHEMA_PLAN.md](TSV_SCHEMA_PLAN.md)

---

## 1. 重构目标与“零功能破坏”四项铁律

在不改变任何现有玩法手感、视觉表现、场景序列化引用与 19 个 Editor 验收脚本的前提下，达成四大工程目标：
1. **结构清晰与分层解耦**：通过四层架构与 `.asmdef` 程序集边界，彻底剥离“纯游戏规则（Domain）”与“Unity 引擎/表现（Infrastructure & Presentation）”。
2. **单一职责与模块化**：拆解 `BattleSession`、`BattleEnemy`、`SpecialAmmo`、`BattleItemChoiceView`、`GunRuntime`、`RunState` 六大职责集中类，使其易于独立修改与单元测试。
3. **通用能力唯一入口**：按 [COMMON_FUNCTION_REGISTRY.md](COMMON_FUNCTION_REGISTRY.md) 收口 28 项通用服务，消除多套命中结算、裸 `Instantiate/Destroy`、手写 UI 弹簧与散落物理查询。
4. **TSV 数据驱动与稳态零 GC**：按 [TSV_SCHEMA_PLAN.md](TSV_SCHEMA_PLAN.md) 用 12 张 TSV 表接管全部硬编码数值，同时消除后期密集战斗中的托管内存分配与 CPU 尖峰。

**执行铁律**：
- **先建门面、后替内核**：所有现有公共类与方法签名在迁移期内保持兼容，仅将内部实现替换为对新模块服务的转发。
- **确定性快照锁死行为**：固定随机种子，对 5 把武器 × 39 种配件 × 7 套流派预设建立重构前后的数值与波次快照比对，要求 **100% 零偏差**。
- **配置表预编译**：TSV 在 Editor 期校验并编译为只读强类型 `BalanceCatalog`，绝不在战斗帧循环内解析文本。
- **性能改动数据说话**：每一项性能优化均以工程内置的 `BattleFrameTrace`（`frames.csv` / `engine.csv`）采样指标验收。

---

## 2. 现有代码结构深度诊断

### 2.1 六大核心类职责过载清单

| 类名（行数） | 当前混杂的跨层职责 | 修改维护痛点 |
| :--- | :--- | :--- |
| `BattleSession.cs` (~940 行) | 场景组合根、10 个对象池创建、输入轮询、波次推进、落点射线检测、武器发射与连发协程、锁定索敌、爆炸/跳电/黑洞/回旋/接力结算、掉落计算、双武器替换、屏幕状态切换、`Time.timeScale` 与鼠标锁定 | 新增一种弹芯、一种掉落或一个 UI 弹窗都必须改 `BattleSession`，任何改动辐射全局 |
| `BattleItemChoiceView.cs` (~670 行) | 升级三选一卡片绑定、入场/悬浮/退出曲线动画、精英宝箱 5 选 2 克隆改写、材质实例创建、配件作用域硬编码映射、CSV 文本懒加载与每次绑卡正则染色 | 选卡视图、宝箱逻辑、配件元数据查询与通用卡片动效强绑定，ShopView 与 EliteChestView 被迫反向依赖它作为图标/材质库 |
| `SpecialAmmo.cs` (~590 行) | 蓄力激光引导扣费与射线穿透、正负磁极状态机、同体共鸣球落雷协程、异体 13 段噪声磁力线切割协程、帕鲁翠鸟上限淘汰与索敌开火协程、直接创建 `LineRenderer` 与 `GameObject` | 三套完全独立的复杂特殊弹种写在同一组件内，且各自用协程与裸 `Destroy` 管理生命周期 |
| `BattleEnemy.cs` (~520 行) | 网格烘焙测量 `restBounds`、刚体与地形贴合、障碍球扫绕行、近战/远程/自爆 AI、4 种异常状态计时与疫病多武器来源分摊、受击硬直/击退/闪白、死亡爆裂与 80% 帧掉宝控制 | AI 决策、运动学物理、异常 Buff 结算、骨骼动画采样与渲染属性块混为一体 |
| `GunRuntime.cs` (~410 行) | 枪械基础表 `GunStats`、弹芯三级倍率表、30+ 配件槽位编译算法、换弹计时、长按蓄力分段扣弹状态机、持续引导激光扣费、双发/轮奏游标推进 | “静态槽位编译器”与“动态开火状态机”及“硬编码数值表”耦合，扩充新配件需在巨型 `switch` 中穿插状态位 |
| `RunState.cs` (~210 行) | 经验升级曲线、待领奖励计数、普通与宝箱升档随机抽卡、5 槽水源商店库存与稀有度定价、12 枪槽 + 15 背包数组管理、合成触发、换枪溢出迁移 | 成长、抽卡、商店、背包四个独立领域耦合，且 `Bag` / `Equipment` 数组直接暴露给 UI 读写 |

### 2.2 跨层穿透与架构隐患
1. **UI 反向修改领域状态**：例如 `UpgradeStationView.FinishPartDrag` 直接执行 `run.Bag[from - run.Equipment.Length] = null;` 绕过了 `RunState` 校验；`ShopView`、`UpgradeStationView`、`BattlePauseView` 直接遍历内部数组。
2. **双源配置与隐式规则不一致**：`InstrumentRound` ScriptableObject 上暴露了 `cadence / speed / damage / range` 序列化字段，但实际战斗数值全由 `GunRuntime` 决定，极易误导策划在 Inspector 调参无效；`PartScope` 在 `BattleItemChoiceView.GetInfo` 与 `GunRuntime` 中分别维护了一份 `switch`。
3. **缺乏程序集隔离**：无 `.asmdef` 约束导致任何 UI 或 World 脚本均可随时引用并调用任意内部战斗状态，编译也无法增量隔离。

---

## 3. 目标四层模块化架构与程序集设计

### 3.1 分层架构与单向依赖关系

```mermaid
flowchart TD
    ED["S.Gameplay.Editor<br/>TSV 导入校验 / BalanceCatalog 构建 / 自动化诊断"]
    PR["S.Gameplay.Presentation<br/>UGUI 视图 & Presenter / 武器角色动画 / 材质与特效表现"]
    IN["S.Gameplay.Infrastructure<br/>BalanceCatalog 读取 / ContentCatalog / 对象池工厂 / NonAlloc 物理 / 输入与场景适配"]
    AP["S.Gameplay.Application<br/>战斗状态机 / 武器发射编排 / 命中与状态结算服务 / 背包与奖励用例 / 领域事件总线"]
    DM["S.Gameplay.Domain (纯 C# · 零 UnityEngine 引用)<br/>槽位编译器 / 背包与合成规则 / 经验与抽卡算法 / 商店规则 / 波次威胁时间线 / 数值模型"]

    ED --> PR
    ED --> IN
    ED --> AP
    ED --> DM
    PR --> AP
    PR --> IN
    IN --> AP
    IN --> DM
    AP --> DM
```

### 3.2 推荐目录结构规划

```text
Assets/_Game/
  Data/
    Balance/                        # 12 张源 TSV 配置表（策划唯一改数入口）
      Player.tsv / Weapons.tsv / Ammo.tsv / SpecialAmmo.tsv
      Parts.tsv / PartEffects.tsv / PartsText.tsv / Statuses.tsv
      Enemies.tsv / SpawnRules.tsv / EconomyAndWorld.tsv / Trials.tsv
  Res/
    Data/
      BalanceCatalog.asset          # Editor 校验预编译产物（运行时只读）
      ContentCatalog.asset          # 稳定资源键 -> Prefab/Mesh/Material/Sprite/Clip 映射
  Scripts/
    Domain/                         # S.Gameplay.Domain.asmdef (noEngineReferences: true)
      Balance/                      # 只读数据行结构体 (WeaponRow, AmmoRow, PartEffectRow...)
      Weapons/                      # LoadoutCompiler, CompiledGunPlan, WeaponStateMachine
      Inventory/                    # InventoryGrid, FusionRules, RackTransferRules
      Progression/                  # ExperienceCurve, RewardRoller, ShopRules
      Spawning/                     # WaveTimeline (原 RunDirector 纯规则核)
    Application/                    # S.Gameplay.Application.asmdef
      Context/                      # BattleContext, IBattleClock, IBattleScheduler
      Combat/                       # CombatResolver, StatusService, DamageLedger
      Weapons/                      # WeaponFireService, WeaponLoadoutService
      Economy/                      # InventoryService, RewardService, ShopService, WorldSiteService
      Flow/                         # BattleStateMachine, EnemyRegistry
    Infrastructure/                 # S.Gameplay.Infrastructure.asmdef
      Balance/                      # GameDataCatalog, PartTextService
      Content/                      # UnityContentCatalog
      Pooling/                      # PooledObjectFactory (统一管理弹体/光束/粒子/泼墨/UI标记池)
      Physics/                      # UnityPhysicsQueryService (全 NonAlloc + 预分配缓冲)
      Spatial/                      # UniformCrowdGrid (替代 6 趟全量 List.Sort 的敌群空间网格)
      InputAndScene/                # UnityInputReader, SceneFlowService
    Presentation/                   # S.Gameplay.Presentation.asmdef
      Compat/                       # BattleSession (薄组合根+兼容门面), BattleEnemy (组件协调壳)
      Enemies/                      # EnemyBrain, EnemyMotor, EnemyPoseSampler, EnemyDeathController
      Ammo/                         # BeamPresenter, MagnetFieldService, PaluSummonService, InkSplashPool
      UI/                           # PartVisualLibrary, HudView, ChoicePresenter, StationPresenter, ShopPresenter
      World/                        # LandscapeDayNight, LandscapeGrassField, EliteContours...
    Editor/                         # S.Gameplay.Editor.asmdef
      Balance/                      # TsvTableReader, BalanceValidator, BalanceCatalogBuilder, ParitySnapshotTests
      DiagnosticsAndBuilders/       # 现有 19 个 Editor 构建与自动化校验工具
```

---

## 4. 核心模块解耦与重构代码骨架方案

> 以下代码骨架展示重构后的接口契约、模块化拆分方式及旧入口兼容门面设计（当前仅作方案蓝图，不写入工程 `.cs`）。

### 4.1 统一战斗组合根与 `BattleSession` 兼容门面（Facade）

`BattleSession` 从 940 行的“全能上帝类”退化为 **150 行以内的场景序列化绑定器 + `BattleContext` 组装根 + 旧公共 API 转发门面**：

```csharp
namespace S.Battle
{
    public sealed class BattleSession : MonoBehaviour
    {
        // 保留全部现有 [SerializeField] 字段名，确保 Map01.unity / WalkTest.unity 零重绑直接运行
        [SerializeField] bool practiceRange;
        public SpawnRules waves = new SpawnRules();
        public EnemySpec[] roster;
        public MeshCollider ground;
        public Camera eyes;
        public BattleHudView hudPrefab;

        private BattleContext _ctx;

        void Awake()
        {
            // 一次性构建模块化上下文：注入配置目录、NonAlloc物理、统一对象池、状态机与各领域服务
            _ctx = BattleContextBuilder.Build(this, practiceRange);
            _ctx.StateMachine.TransitionTo(ScreenState.Playing);
        }

        void Update()  => _ctx.Loop.TickUpdate(Time.deltaTime, Time.unscaledDeltaTime);
        void LateUpdate() => _ctx.Loop.TickLateUpdate(Time.deltaTime, Time.unscaledDeltaTime);

        // === 兼容转发层：既有外部调用与 19 个 Editor 验收脚本零改动 ===
        public ScreenState Screen => _ctx.StateMachine.Current;
        public bool Playing => _ctx.StateMachine.IsPlaying;
        public void DamagePlayer(float damage) => _ctx.Combat.DamagePlayer(damage);
        public void Collect(int xp) => _ctx.Rewards.GrantExperience(xp);
        public void Choose(int index) => _ctx.Rewards.CommitSelection(index);
        internal bool MovePart(int from, int to) => _ctx.Inventory.TryMoveOrFuse(from, to);
        public void Pause() => _ctx.StateMachine.TransitionTo(ScreenState.Pause);
        public void Resume() => _ctx.StateMachine.ResumeGameplay();
        public void Restart() => _ctx.SceneFlow.ReloadCurrent();
    }
}
```

### 4.2 唯一命中与异常状态结算入口（`ICombatResolver`）

将原先散落在 `BattleSession.Contact`、`InstrumentProjectile.Hit`、`BattleEnemy.Hit`、`WaterGrenade.OnCollisionEnter` 的 4 套伤害逻辑统一收口：

```csharp
namespace S.Gameplay.Application.Combat
{
    public readonly struct HitRequest
    {
        public readonly Shot ShotSnapshot;
        public readonly EnemyHandle Target;          // 为空表示仅命中场景墙地
        public readonly Vector3 Point, Normal, IncomingDir;
        public readonly float BaseDamage;
        public readonly DamageChannel Channel;       // Direct / Blast / Lightning / FocusBurst / Magnet / Gravity / DoT
        public readonly bool CanTriggerProcs;        // 防止爆炸/跳电无限自递归
    }

    public interface ICombatResolver
    {
        HitOutcome ApplyHit(in HitRequest request);
        void DamagePlayer(float rawDamage);
    }
}
```
- **统一流水线**：`ApplyHit` 内部按固定顺序执行：`有效性与无敌靶检查 → 扣血与击退裁决 → IDamageLedger 按武器源记账 → IStatusService 施加灼烧/疫病/寒冰/减速 → 爆炸/跳电范围派生（走 NonAlloc 物理查询） → 特殊弹附着（磁极/帕鲁/黑洞） → 回旋返射与谢幕礼/狩接力触发 → 发布 HitConfirmedEvent 驱动准星反馈与死亡掉落`。

### 4.3 枪械链式编译器与开火状态机分离（拆分 `GunRuntime`）

将 `GunRuntime` 拆分为两个纯 `Domain` 类，彻底告别巨型 `switch`：
1. **`LoadoutCompiler`（无状态纯函数）**：输入 `(WeaponRow, ReadOnlySpan<ChainItem>, IGameDataCatalog)`，按 `Parts.tsv` 的 `logicScope` 与 `PartEffects.tsv` 的 `stackMode`（`Multiply / Add / FirstWins / LastWins`）四阶段输出不可变的 `CompiledGunPlan`（含每槽预编译 `ShotTemplate`、`SlotInfluenceMatrix` 与 `CopySourceMap`）。只有在升级台发生装备变更时才重编译一次。
2. **`WeaponStateMachine`（轻量运行时状态）**：仅维护 `Ammo`、`ReloadLeft`、`Cooldown`、`Cursor`、`ChargeState`、`ChannelState`，接收 `FireInput(pressed, held, dt)` 输出 `FireCommand`。`BattleItemChoiceView` 的图标材质库也一并独立为 `PartVisualLibrary`（ScriptableObject），切断 `ShopView` / `UpgradeStationView` 对选卡界面的反向依赖。

### 4.4 `BattleEnemy` 与 `SpecialAmmo` 组件化拆分

- **`BattleEnemy` 拆分为 5 个内聚子模块**：
  1. `EnemyVitals`（生命、SpawnVersion 代际号、无敌靶标记、死亡单次锁）；
  2. `EnemyStatusTracker`（根据 `Statuses.tsv` 维护灼烧、多源疫病分摊、10 层寒冰冻结、减速与引力牵引向量）；
  3. `EnemyBrain`（近战追击、远程射击+侧移、自爆逼近状态切换）；
  4. `EnemyMotor`（刚体速度合成、地面高度缓存贴合、球扫绕障与击退衰减）；
  5. `EnemyVisualController`（`SampleAnimation` 距离分级调度、`_HitFlash` / `_StatusInk` `MaterialPropertyBlock` 更新与 80% 爆裂掉宝钩子）。
- **`SpecialAmmo` 按弹种策略拆分为 3 个独立服务**：
  1. `ChannelLaserService`（池化 `LineRenderer` 与墙面终点特效，走 `IPhysicsQueryService.RayPierceNonAlloc`）；
  2. `MagnetFieldService`（池化正负磁极标记、同体共鸣球与异体磁力线，复用固定缓冲做胶囊体切割检测）；
  3. `PaluSummonService`（池化翠鸟实体与破壳碎片，由 `IBattleScheduler` 驱动 `0.75s` 索敌射击，无需每只伙伴常驻协程）。

### 4.5 TSV 类型化读取器与唯一数据入口骨架

```csharp
namespace S.Gameplay.Domain.Balance
{
    public interface IGameDataCatalog
    {
        PlayerRow Player { get; }
        EconomyWorldRow Economy { get; }
        ref readonly WeaponRow GetWeapon(WeaponId id);
        ref readonly AmmoRow GetAmmo(PartId id, int level);
        ref readonly PartRow GetPart(PartId id);
        ref readonly PartEffectRow GetPartEffect(PartId id, int level);
        ref readonly EnemyRow GetEnemy(EnemyId id);
        ref readonly SpawnRuleRow GetSpawnRule(string mapId);
        ReadOnlySpan<TrialRow> Trials { get; }
    }
}
```
- `ref readonly` 结构体返回保证战斗热路径读取配置**零拷贝、零装箱、零堆分配**。

---

## 5. 代码级性能优化改进方案（精确到具体类与方法）

以下优化项全部基于当前代码实测走读得出，完全不改变游戏数值、视觉与物理判定语义：

### 5.1 P0 级优化：彻底消除战斗稳态托管内存分配（0 GC 热路径）

| 序号 | 现状热点定位（文件与方法） | 性能问题根因 | 重构优化方案 |
| :---: | :--- | :--- | :--- |
| **1** | `PartFlight.Sweep`、`FocusBeam.Trace`、`SpecialAmmo.TracePulse` | 当 `Pierce > 0` 或发射蓄力激光时，每帧/每脉冲调用 `Physics.SphereCastAll` / `RaycastAll` 分配新 `RaycastHit[]`，再调用 `Array.Sort` 闭包比较 | 统一收口到 `IPhysicsQueryService`：使用预分配 `RaycastHit[64]` + `SphereCastNonAlloc` / `RaycastNonAlloc`；由于穿透次数通常为 `1~6`，使用**无委托原地插入排序**或前 `K` 小选择，实现 **0 Bytes GC** |
| **2** | `BattleSession.Contact`、`WaterGrenade.OnCollisionEnter`、`SpecialAmmo.MagneticLine / AllyFire`、`BattleWorldRewards.PlaceAt` | 每次爆炸/跳电、水冠榴弹落地、磁力线**每帧**切割、帕鲁索敌均调用分配型 `Physics.OverlapSphere` / `OverlapCapsule`；`MagneticLine` 每次还 `new Dictionary<BattleEnemy, float>()` | 全部替换为 `OverlapSphereNonAlloc` / `OverlapCapsuleNonAlloc`（带容量满自动翻倍保护的共享工作缓冲）；磁力线受击冷却表改为对象池复用的定长小数组或 `Clear()` 复用字典 |
| **3** | `BattleSession.Launch`（聚焦脉冲）、`GravityWell` + `GravityFieldParticles`、`SpecialAmmo` | 散射/连发/接力触发的非持续 `FocusCore` 每次 `new GameObject("Beam pulse")` 并在 `0.07s` 后 `Destroy`；黑洞每次新建 `ParticleSystem`；激光线、磁极标记、共鸣球、翠鸟均裸 `new` 与 `Destroy` | 全部纳入 `IObjectFactory` 预热池：`FocusBeam` 脉冲池、`GravityFieldParticles` 粒子池、`LineRenderer` 笔线池与特殊弹 3D 标记池，回收时仅 `SetActive(false)` 并重置状态 |
| **4** | `EnemyInkSplash.Create / OnDestroy` 及 `HornWave` 构造函数 | 每杀一只怪都 `new GameObject` + `new Mesh()`（最多 `16×34=544` 顶点数组）并在约 `3.5s` 后 `Destroy(mesh)`；每个 `HornWave` 实例独立 `new Texture2D(21, 21, R8)` | 建立 **固定上限 16 滴顶点的 `EnemyInkSplash` 对象池**（复用同一 `MarkDynamic` `Mesh` 与 `Vector3[544]` 缓冲，未使用墨滴退化为零面积三角形）；`HornWave` 实例随 `InstrumentProjectile` 池化复用，仅在遮挡变化时 `Apply` 纹理 |
| **5** | `BattleSession.RepeatVolley / GravityRain`、`SpecialAmmo.RepeatPulse`、`RunState.FreeBagSlots`、`BattleItemChoiceView.BindCard` | 连发每次 `StartCoroutine` + `new WaitForSeconds(.08f)` 产生迭代器与堆分配；`FreeBagSlots` 每次调用 `Array.FindAll` 分配新数组；选卡每次 `Regex.Replace` 生成富文本 | 用结构体队列 `BattleScheduler` 驱动连发计时；`InventoryGrid` 维护 `O(1)` 增量 `_freeBagCount` 字段；配件富文本在 `BalanceCatalog` 构建期一次性预生成 |

### 5.2 P1 级优化：降低后期满压（72 普通怪 + 精英 + Boss）CPU 峰值

1. **`BattleCrowd.FixedUpdate` 空间加速（替代每物理帧 6 趟 `List.Sort`）**
   - **现状**：每 `FixedUpdate` 最多执行 6 趟 `agents.Sort(CompareLeft)`（`50 Hz × 6 = 300` 次/秒全量 `QuickSort`），内层做四轴 OBB 分离轴投影。
   - **优化**：第 0 趟按 `Left` 排序后，第 `1~5` 趟仅发生微米级推挤，改用 **原地插入排序（Insertion Sort，近乎有序序列为 `O(N)`）** 或 **`2.5m` 固定网格空间哈希（Uniform Spatial Hash）**，并在四轴 SAT 前先用缓存的平面 AABB 快速剔除，可将密集怪群挤推耗时降低 `50%~70%`。
2. **彻底移除战斗态 `BattleMenus.OnGUI()` 开销（消除 `FrameTask.HudGUI`）**
   - **现状**：`BattleSession.Update` 执行 `menus.enabled = InteractionPrompt != null;`。一旦玩家靠近宝箱、升级台或商店 `2.5m` 内，`BattleMenus.OnGUI` 每帧执行多次 IMGUI `GUIStyle` 度量与矩阵绘制；且脚本内仍残留已由 UGUI 接管的旧版 IMGUI 升级选卡代码。
   - **优化**：在 `BattleHudView` 上增加一个轻量 UGUI `InteractionPromptText`（仅在提示文本变化时 `SetText` 与显隐），停用运行时 `BattleMenus.OnGUI`，战斗期 IMGUI 开销直接降为 **0 ms**。
3. **索敌与资源预热微优化**
   - `BattleSession.Track`：将循环内的 `Vector3.Angle(view.forward, dir) <= 17.5f`（含开方与 `acos`）替换为预计算余弦点积 `Vector3.Dot(view.forward, dirNormalized) >= Cos17_5Deg`。
   - `HornWave.Begin / Advance`：仅当波前包围球与 `MapMask` 存在碰撞体交集时才对未遮挡纹素做增量射线检测，静态空旷区实现 **0 次**逐纹素 `Linecast`。
   - `ContentCatalog` 跨局静态缓存：避免每次 `Restart()` 重载 `Map01` 时重复执行 `Resources.LoadAll<InstrumentRound>` 与 Shader/Mesh 查找。

### 5.3 P2 级优化：UI 实例化与预览相机减负
- **`EliteChestView.Show` 视图复用**：不再在进入宝箱或切换“替换武器”子态时反复 `Instantiate(library)` 与 `Destroy(layout.gameObject)`，改为持久持有 5 卡位宝箱面板与 3 卡位替换面板，通过 `SetActive` 切换。
- **性能量化验收红线**：在 `BattleFrameSimulation` 同一自动化压测剧本下，稳态战斗帧（无新类型首次预热时）**主线程托管内存分配 = 0 B/frame**，满怪 `P95` 主线程帧耗时较重构前基线下降或不高于 `100%`，`Gen0 GC` 次数显著下降。

---

## 6. 七阶段无损渐进迁移路线图

```text
阶段 0：基线锁定与校准 ──► 阶段 1：TSV 数据管道上线 ──► 阶段 2：Domain 纯规则抽离 ──► 阶段 3：Infrastructure 统一底座
                                                                                                  │
阶段 6：旧代码清理与封版 ◄── 阶段 5：UI Presenter 与池化收口 ◄── 阶段 4：BattleSession / Enemy / SpecialAmmo 拆分
```

| 阶段 | 核心交付物 | 零回归保护措施 |
| :--- | :--- | :--- |
| **阶段 0：建立基线与文档校准** | 跑通 `StartMenu / StartRoom / Map01 / WalkTest` 与现有 19 个 Editor 检查工具；用 `BattleFrameTrace` 录制 30s 基准 `frames.csv`；校准 `EditorBuildSettings` 中残留的 `Day/Night` 场景记录。 | 不改任何运行时代码，保存基准性能与数值快照。 |
| **阶段 1：接入 12 表 TSV 与校验构建器** | 实现 `TsvTableReader`、`BalanceValidator`、`BalanceCatalogBuilder` 与 `IGameDataCatalog`；按 [TSV_SCHEMA_PLAN.md](TSV_SCHEMA_PLAN.md) 导出 12 张与当前硬编码完全一致的 TSV 表并生成 `BalanceCatalog.asset`。 | 开启 `TsvCatalogWithParityAssert` 双源断言开关：运行时同时算旧常量与新 TSV，任何不一致立即报错。 |
| **阶段 2：抽离 `S.Gameplay.Domain` 纯规则层** | 建立 `Domain.asmdef`（禁用 Unity 引用）；拆出 `LoadoutCompiler`、`WeaponStateMachine`、`InventoryGrid`、`RewardRoller`、`ShopRules`、`WaveTimeline`。 | 旧 `GunRuntime`、`RunState`、`RunDirector` 保留原类名与方法签名，内部委托给 `Domain` 对象；补齐 EditMode 单测。 |
| **阶段 3：落地 `Infrastructure` 统一通用入口** | 建立 `UnityContentCatalog`、`PooledObjectFactory`、`UnityPhysicsQueryService`（全 `NonAlloc`）、`BattleScheduler`、`UnityInputReader`、`SceneFlowService`。 | 按 [COMMON_FUNCTION_REGISTRY.md](COMMON_FUNCTION_REGISTRY.md) 逐项登记切换状态，先在独立测试中验证池回收清理。 |
| **阶段 4：拆分 `BattleSession`、`BattleEnemy` 与 `SpecialAmmo`** | 上线 `BattleContext`、`CombatResolver`、`StatusService`、`DamageLedger`；将 `BattleEnemy` 拆为 5 个子组件、`SpecialAmmo` 拆为 3 个独立弹种服务；完成 `EnemyInkSplash` / `FocusBeam` / `GravityField` 池化与 `BattleCrowd` 空间加速。 | `BattleSession` 保持全部序列化字段与公共方法转发，已有场景 `.unity` 与 Prefab 无需重绑。 |
| **阶段 5：UI Presenter 解耦与移除战斗 IMGUI** | 抽离 `PartVisualLibrary`；将交互提示迁入 `BattleHudView` 并停用战斗态 `BattleMenus.OnGUI`；`UpgradeStationView` / `ShopView` / `EliteChestView` 改为只读快照 + 提交 `InventoryCommand`；复用 `UiPressAnimator` 按钮弹性组件。 | 逐页执行 `BattleArenaHudCheck`、`BattleHudPlayCheck`、`EliteChestReview`、`StartMenuFlowCheck`、`WeaponCyclePlayCheck` 验收。 |
| **阶段 6：性能复测、开关收敛与旧实现清理** | 复跑 `BattleFrameTrace` 对照阶段 0 基线，确认帧耗时与 GC 达标；关闭双源回退开关，清理废弃硬编码分支与死代码，锁定 `.asmdef` 引用边界。 | 全量 EditMode + PlayMode 回归通过后封版。 |

---

## 7. 关键风险识别与架构决策建议

1. **`S.Core.Part` 枚举历史空洞兼容**：索引 `0..3` 与 `15` 已废弃，`LongRange (7)` 已移出奖励池，但场景/预制体中仍有序列化整型绑定。**决策**：严禁重排 `Part` 枚举整型值，在 `Parts.tsv` 中通过 `legacyEnumId` 永久锁定映射。
2. **`InstrumentRound` 与 TSV 职责重叠**：`Resources/BattleRounds/*.asset` 上现有 `damage / speed / range / cadence` 字段与 `GunRuntime` 重复。**决策**：保留 `InstrumentRound` 仅作为表现资产容器（飞行网格、命中网格、材质、锁敌窗口尺寸），将数值字段标记 `[Obsolete]` 并由 `Weapons.tsv` + `Ammo.tsv` 唯一驱动。
3. **发布包读取方式决策**：若正式包不需要玩家自行热改外部 TSV 文件，**强烈推荐采用 Editor 预编译 `BalanceCatalog.asset`**（打包无 I/O 解析尖峰、防篡改）；若测试包需支持外置热调，可在开发构建（`DEVELOPMENT_BUILD`）开启 `StreamingAssets/Balance/*.tsv` 覆盖加载钩子，同样经 `BalanceValidator` 校验后构建内存 `BalanceCatalog`。
4. **暂不盲目引入 Addressables**：当前项目体量紧凑且美术资产规范清晰，首轮重构先通过 `IContentCatalog` 隔离 `Resources.Load` 与直接引用即可获得彻底解耦，避免同时变更打包管线放大风险。
