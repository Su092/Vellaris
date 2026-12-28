# 通用功能唯一入口登记表（Common Function Registry）

> **维护状态**　2026-12-28 更新。下表记录调用约定和迁移边界，实际验证结果见 [实施记录](IMPLEMENTATION_REPORT.md)。
> **核心目标**：保证工程内每一项通用能力只有**唯一正式入口**，杜绝跨模块重复造轮子、多处直接操作底层数组或散落调用 Unity 静态 API。新增或修改功能前必须先检索本表。

---

## 1. 准入与演进状态定义

| 迁移状态 | 定义与代码约束 |
| :--- | :--- |
| **现状（Legacy）** | 能力散落在多个 MonoBehaviour 或静态工具中，尚未接入统一服务接口。 |
| **兼容转发（Facade）** | 新服务已上线；旧公共入口（如 `BattleSession.Contact`、`RunState.Move`）保留签名，内部仅做一行转发以兼容既有场景与测试反射契约。 |
| **已切换（Active）** | 所有运行时业务、UI 视图与编辑器工具均已改为调用唯一正式入口。 |
| **待清理（Deprecated）** | 旧入口标记 `[Obsolete]` 并带调用告警计数，仅作版本回退保护。 |
| **已移除（Removed）** | 旧重复实现（如 `BattleMenus.OnGUI` 战斗期 IMGUI、多处分配型 `Physics.*All`）已彻底删除。 |

---

## 2. 运行时与基础通用功能总表

### 2.1 配置数据与资源目录

| 功能 ID | 历史散落实现 | 唯一正式入口（实际落地类/接口） | 请求 / 返回模型 | 允许调用层 | 状态 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `data.balance_query` | `SData.PlayerDef`、`GunStats.For`、`GunRuntime.Build`、`RunDirector`、`BattleEnemy.Init`、`RunState.ShopStock` | `S.Core.Balance.IGameDataCatalog` / `GameDataCatalog.Current`（`BalanceDatabase` + `BalanceCatalogAsset`） | 主键/枚举 ID → `O(1)` 只读强类型结构体（`PlayerRow`、`WeaponRow`、`AmmoRow`、`PartRow`、`PartEffectRow` 等） | Domain、AppServices、Infrastructure | 已切换 |
| `data.part_text` | `PartTextCatalog.Read`、`BattleItemChoiceView.GetInfo`（每次绑卡 `Regex.Replace`） | `PartVisualLibrary.GetInfo` / `GetHighlightedDescription`（经 `GameText.PartText` 读取当前语言的 `PartTextRow` 预编译文本） | `(Part, level)` → `PartDisplayInfo` + 预编译 `<color=#943B59>` 富文本 | Presentation | 已切换 |
| `content.asset_resolve` | `Resources.Load("配件文案清单")`、`Resources.LoadAll<InstrumentRound>("BattleRounds")`、`SpecialAmmo.Bind`、`EliteContours` | `S.Infrastructure.Content.ContentCatalog` | `GetRoundCore`、`TuningForkRound`、`EnergyStrokeShader`、`EliteContourShader`、`TryGetSpecialMesh`（单次预热缓存） | Infrastructure、Presentation | 已切换 |

### 2.2 对象池与实体生命周期

| 功能 ID | 历史散落实现 | 唯一正式入口（实际落地类/接口） | 请求 / 返回模型 | 允许调用层 | 状态 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `pool.spawn` | `FriendlyShots.Get()`、`new GameObject("Beam pulse")`、`new GameObject("引力场粒子")`、`AmmoArt.Model`、`EnemyInkSplash.Create` | `S.Infrastructure.Pooling.BattleObjectFactory`（含弹体池、聚焦脉冲池、激光 `LineRenderer` 池、特殊弹模型池、引力场粒子池）+ `EnemyInkSplash.Acquire` | 按类型/模型键获取已重置实例 | AppServices、Infrastructure、Presentation | 已切换 |
| `pool.release` | `Destroy(pulse.gameObject, .07f)`、`Destroy(core)`、`Destroy(line.gameObject)`、`EnemyInkSplash` `Destroy` | `BattleObjectFactory.TickBeamPulses / ReleasePooledLine / ReleasePooledModel / ReleaseGravityField` + `EnemyInkSplash.ReleaseToPool` | 自动停用重置并压回池栈（测试引用契约实体走 `ReleaseTransient`） | AppServices、Infrastructure、Presentation | 已切换 |
| `vfx.transient_play` | `SpecialAmmoPresentation.Play`、`ModifierEffects.Blast / Lightning / Ring / StatusDabs / IceChips`、`WaterDropRound.Splash` | `SpecialAmmoPresentation` + `ModifierEffects` + `HornWave.GetSharedOpenMask`（开阔地复用共享 `R8` 遮罩贴图） | 统一材质属性块与粒子池表现驱动 | Presentation | 已切换 |
| `time.effect_scheduler` | `BattleSession.RepeatVolley`、`GravityRain`、`SpecialAmmo.RepeatPulse` 协程 + `new WaitForSeconds(.08f)` | `S.Infrastructure.Scheduling.BattleScheduler`（由常驻 `SpecialAmmo.Update` 帧驱动） | 零分配结构体计时队列（自动随 `Playing` / `Victory` / `Defeat` 冻结与清理） | AppServices、Infrastructure | 已切换 |

### 2.3 武器构筑、发射与战斗结算

| 功能 ID | 历史散落实现 | 唯一正式入口（实际落地类/接口） | 请求 / 返回模型 | 允许调用层 | 状态 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `weapon.resolve_rack` | `GunRuntime.Refresh`、`GunRuntime.Build`、`AffectsSlot`、`CopySource` | `S.Core.Weapons.LoadoutCompiler.Compile`（`GunRuntime` 薄门面转发） | TSV `logicScope` / `stackMode` 驱动四阶段链式槽位编译 | Domain（`S.Gameplay.Domain`） | 兼容转发 |
| `weapon.trigger_emit` | `GunRuntime.Trigger / TryFire / Fire` + `BattleSession.FireGroup / Emit / Volley / Launch` | `S.Core.Weapons.WeaponStateMachine` + `BattleSession.Emit / LaunchProjectile` + `SpecialAmmo` 三大独立弹种服务 | `GunRuntime.CycleMode` 按 `Weapons.tsv` 和生效配件切换。三连发输入由状态机排队，配件额外连发走 `BattleScheduler` | Domain、AppServices | 已切换 |
| `weapon.reload_switch` | `GunRuntime.StartReload`、`BattleSession.EquipConfigured / SelectStationWeapon / ReplaceGun` | `WeaponStateMachine.StartReload / CancelCharge` + `BattleSession.EquipConfigured` | 统一处理取消蓄力、停止持续光束、切换枪架与弹匣同步 | Domain、AppServices | 已切换 |
| `combat.apply_hit` | `BattleSession.Contact`、`InstrumentProjectile.Hit`、`WaterGrenade.OnCollisionEnter`、`SpecialAmmo` 伤害散落 | `S.AppServices.CombatResolver.ApplyContact / ApplySecondaryHit`（`BattleSession.Contact` 单行转发） | 唯一伤害、爆炸、跳电、回弹与接力触发入口 | AppServices | 兼容转发 |
| `combat.apply_status` | `BattleEnemy.ApplyStatus`、`TickStatus`、`SlowFor`、`PullToward` 内联 | `S.AppServices.Enemies.EnemyStatusController`（配置由 `Statuses.tsv` 驱动） | 统一管理灼烧、疫病多源叠层、寒冰 10 层冻结、垂舌铃减速与引力牵引 | AppServices | 已切换 |
| `practice.damage` | 靶场单靶与全场秒伤 | BattleEnemy.Hit → PracticeDamage.Record / Advance / Reset | 以游戏时间统计最近一秒、峰值与累计命中，不写入闯关伤害 | Domain、Battle、UI | 已接入 |
| `combat.damage_ledger` | `BattleSession.RecordDamage`、`BattleEnemy.Hit` 内疫病分摊循环 | `S.AppServices.DamageLedger`（`Record` / `RecordPlagueTick` / `GetDamage`） | 统一记录直击与持续异常分摊伤害，供结算页只读查询 | AppServices、Presentation（只读） | 兼容转发 |

### 2.4 背包、合成、掉落与局内经济

| 功能 ID | 历史散落实现 | 唯一正式入口（实际落地类/接口） | 请求 / 返回模型 | 允许调用层 | 状态 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `practice.inventory` | 靶场取用、替换和卸下 | BattleSession.SelectPracticeTier / MovePart → RunState → InventoryGrid | 仅靶场把背包当作可重复取用的模板，保留最后一枚弹芯 | UI → Battle → Core | 已接入 |
| `inventory.mutate` | 背包移动与丢弃 | BattleSession.MovePart / DiscardPart → RunState → InventoryGrid | 检查界面状态，移动成功后统一刷新，失败不改库存 | UI → Battle → Core | 已接入 |
| `inventory.fusion` | `ItemFusion.CanMerge`、`RunState.Move` | `S.Core.ItemFusion.CanMerge`（上限读取 `EconomyAndWorld.tsv` `maxPartLevel`） | 合成校验由 `InventoryGrid.Move` 统一原子提交 | Domain | 已切换 |
| `inventory.boss_fusion` | 首领融合 | BattleSession.TryFuseParts → RunState.TryFuse → InventoryGrid.TryFuse | 主、副槽索引，成功后扣次数并刷新装备。继承由 LoadoutCompiler 结算 | Battle → Core | 逻辑已接入，交互待做 |
| `progression.preparation` | 水晶球 | PreparationStore.Load / Save → Preparation | 屏蔽名单、魔法物品解锁和携带状态。RewardRoller 开局复制屏蔽名单 | UI、AppServices、Core | 已接入 |
| `progression.exchange` | 等价交换 | ExchangeContract.Roll → BattleSession.SelectContract | 关卡种子决定三选一，计时或击败目标后单次结算 | UI → Battle → Core | 已接入 |
| `inventory.transfer_gun` | `RunState.Overflow`、`RunState.TransferRack`、`RunState.UseSlots` | `InventoryGrid.Overflow / TransferRack / UseSlots`（`RunState` 转发） | 自动压缩旧槽、保护末位唯一弹芯并将溢出配件转入背包空位 | Domain、AppServices | 兼容转发 |
| `reward.roll_offers` | `RunState.Roll`、`RunState.RollChest` | `S.Core.Progression.RewardRoller`（确定性 `System.Random(seed)` + `Parts.tsv` `inRewardPool`） | 升级、精英宝箱、首领奖励和商店均在抽取时排除屏蔽配件 | Domain | 兼容转发 |
| `reward.grant_commit` | 等级与宝箱 | BattleSession.Choose / ConfirmChest → RewardFlow.Choose / CommitParts | 同一奖励界面由 RewardFlow 保存选择状态，入包走 RunState | Battle → Flow → Core | 已接入 |
| `shop.merge` | 商店随机三合一 | BattleSession.TryShopMerge → RunState.ShopStock.TryMerge → InventoryGrid.TryMergeThree | 三个背包槽位快照，按局计次。PreviewMerge 预览失败补偿，RewardRoller 按大类抽取 | UI → Battle → Core | 已接入 |
| `shop.transaction` | 购买与刷新 | BattleSession.BuyMerchandise / RefreshShop → RunState.ShopStock.Buy / Refresh | 费用和价格由库存对象读取，UI 只展示结果 | UI → Battle → Core | 已接入 |

### 2.5 波次导演、物理查询、状态机与 UI 交互

| 功能 ID | 历史散落实现 | 唯一正式入口（实际落地类/接口） | 请求 / 返回模型 | 允许调用层 | 状态 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `wave.director_tick` | `RunDirector.Tick / SpawnHealth` | `S.Core.Spawning.WaveTimeline`（读取 `SpawnRules.tsv` 与 `Enemies.tsv`，`RunDirector` 转发） | 输出波次人数、精英计数、Boss 触发与威胁压力曲线 | Domain | 兼容转发 |
| `enemy.spawn_registry` | `BattleSession.TrySpawn / SpawnAt / Retire / EnemyDied`、`nightEnemies`、`regularAlive` | `S.AppServices.EnemyRegistry`（`Enemies.tsv` 权重建池、地形避障、夜景切换、最多 20 具休眠模型栈） | `BattleSession.SpawnAt / TrySpawn / Retire` 单行转发 | AppServices | 兼容转发 |
| `character.locomotion` | 敌人独立循环片段与附加摆动 | `S.Player.QingciLocomotion`、`QingciElasticMotion` | `BattlePlayerView.MotionSource` 提供角色骨架、片段及弹性参数。敌人通过 `EnemyCharacterPose` 取样，由 `EnemyMotion` 映射到各体型 | Player / Battle | 已接入 |
| `world.site_placement` | `BattleWorldRewards` 硬编码刷新时间与 Weibull 参数 | `BattleWorldRewards`（读取 `EconomyAndWorld.tsv` 升级台 Weibull 参数、商店周期与宝箱经验） | 统一管理升级台、商店、精英宝箱落点与交互提示字符串 | AppServices | 已切换 |
| `physics.query_nonalloc` | 批量物理查询 | PhysicsQueryService.OverlapBox / OverlapSphere / OverlapCapsule / RaycastSorted / SphereCastSorted | Box 使用调用方缓存。EnemyRegistry 出生检查保留固定容量满即占用语义 | Unity 侧 | 已接入 |
| `battle.screen_state` | 暂停、商店、结算 | BattleSession.Show → BattleStateMachine.TransitionTo → ScreenTransition | 纯状态判断在 Flow，时间和光标在 Unity 侧 | Battle → Flow | 已接入 |
| `scene.flow` | `StartMenuPlay.LoadStartRoom`、`StartRoomPortal.TryInteract`、`BattlePauseView`、`BattleSession.Restart` 散落场景名 | `S.Infrastructure.Flow.SceneFlowService.Load(SceneId) / Reload(Scene)` | 集中收口场景名称枚举与 `SceneLoadingView` 异步过渡 | Infrastructure、Presentation | 已切换 |
| `input.frame_snapshot` | 按键与鼠标 | BattleInputSnapshot.Sample | 按 GameSettings 绑定同帧采样，移动轴与灵敏度由 LandscapeWalkTest 读取。交互提示使用 GameSettings.Caption | Battle / Player | 已接入 |
| `ui.settings` | 主菜单与暂停设置 | MenuSettingsPanel → GameSettings / MenuDisplaySettings | 保存后由 SettingsRuntime 应用画面与音量，玩法与输入读取 GameSettings.Current | UI / Infrastructure | 已接入 |
| `audio.scene_music` | 主菜单、大厅、战斗靶场、地图和首领战 | `S.SceneMusicPlayer.CueFor`、`BattleSession.Boss` | 由 SettingsRuntime 创建，双音源共用 SettingsAudioChannel 的音乐通道。曲目位于 `Assets/_Game/Resources/Music`，使用同名 OGG 和 Streaming 导入设置 | UI / Battle | 已接入 |
| `audio.effects` | 战斗、靶场、普通升级选卡与地图环境 | `BattleSession.Sounds` → `SfxRuntime` → `SfxVoicePool` | 业务传入事件和位置。由 [SfxCatalog](AUDIO_SYSTEM.md) 解析音频，统一管理优先级、并发、淡化和设置通道 | Battle / Player / UI | 已接入 |
| `ui.localization` | 主菜单、战斗与装备界面的动态文案及按钮字体 | `S.Loc`、`S.GameText`、`S.LocalizedText` 和 `S.LanguageFonts` | 稳定键或内容 ID → 简中、繁中、英文文本和字体。语言偏好由 `GameSettings` 保存，[维护说明](LOCALIZATION.md) | Presentation、Infrastructure、Editor | 已切换 |
| `ui.press_feedback` | `BattleItemChoiceView.SelectionStretch`、`ShopView` 手写按压动画 | `S.Battle.UI.UiPressAnimator` + `BattleHudView` UGUI 交互提示（已彻底移除 `BattleMenus.OnGUI`） | 统一按钮弹性缩放与延迟提交，战斗期 **0 IMGUI 开销** | Presentation | 已切换 |
| `ui.part_icons` | 选卡、背包、商店、战斗栏与流派体验 | `PartVisualLibrary.BindIcon` → `BattleItemChoiceView.IconFor` | 按 `Parts.tsv` 的 `iconKey` 绑定两套图片。F12 面板、靶场装配和 F8 共用 `PartVisualLibrary.ToggleIconStyle`，战斗中由 `BattleMenus.ToggleIconStyle` 刷新当前图标 | UI | 已接入 |
| `ui.slot_grid_binding` | 配件卡片与槽位 | PartCardBinder.Bind / InventorySlotGrid.FitBagSlots / IPartVisualProvider | BattlePauseView.Slot 保留原序列化类型，显示信息由 PartVisualLibrary.GetInfo 提供 | UI | 已接入 |

---

## 3. 强制入口约束（防劣化红线）

1. **禁止跨层直写状态数组**：UI 层（`UpgradeStationView`、`ShopView`、`BattleItemChoiceView`、`BattlePauseView`）严禁直接修改 `RunState.Bag[]`、`RunState.Equipment[]` 或扣减 `WaterPoints`，写入须经 `BattleSession.MovePart / DiscardPart / BuyMerchandise / RefreshShop / TryShopMerge`，只读用 `RunState.At / FreeBagSlots`。
2. **禁止弹体与特效私自结算伤害**：所有碰撞与持续场命中统一通过 `CombatResolver`（`BattleSession.Contact` / `ApplySecondaryHit`）驱动扣血、异常施加、`DamageLedger` 记账与接力派生。
3. **禁止热路径分配型物理 API 与临时 `Destroy`**：战斗帧循环内严禁引入 `Physics.RaycastAll`、`SphereCastAll`、`OverlapSphere`、`OverlapCapsule`、未池化的 `new Mesh()` / `new Texture2D()` 或 `OnGUI()`；必须走 `PhysicsQueryService`、`BattleObjectFactory`、`EnemyInkSplash` 池与 `ContentCatalog`。
4. **禁止在 `S.Gameplay.Domain` 引入引擎引用**：`Assets/_Game/Scripts/Core/S.Gameplay.Domain.asmdef` 已开启 `noEngineReferences: true`，所有纯规则与 TSV 解析校验必须保持零 `UnityEngine` 依赖。
5. **保持薄门面与序列化兼容**。保留场景字段与自动化测试反射契约。改表后先用 `Tools/Balance/Validate & Build Balance Catalog` 更新资产。只读检查和 `Tools/Validation/Balance TSV Parity` 不再重写资产。

---

## 4. 新增通用功能准入检查清单（Checklist）

在后续开发中准备编写任何辅助方法、管理器或组件前，依次核对以下 7 项：

- [ ] **查重**：本登记表 2.1 ~ 2.5 是否已存在职责相同或相邻的功能 ID？若存在，优先扩展现有接口参数或策略实现。
- [ ] **分层**：纯数值/规则计算是否放在无 `UnityEngine` 依赖的 `S.Gameplay.Domain` 层，且可脱离场景在 EditMode 下单测？
- [ ] **数据驱动**：涉及的阈值、倍率、冷却、概率、文案是否已进入 `Assets/_Game/Resources/Balance/*.tsv`（见 [TSV_SCHEMA_PLAN.md](TSV_SCHEMA_PLAN.md)），并通过 `BalanceParityCheck` 校验？
- [ ] **零分配热路径**：若在 `Update` / `LateUpdate` / `FixedUpdate` 中执行，是否复用了 `PhysicsQueryService` 缓冲与结构体，无闭包/装箱/数组重分配？
- [ ] **池化闭环**：若产生场景内短生命周期对象（弹体、光束、粒子、UI 标记、动态网格），是否在 `BattleObjectFactory` 或专项池中注册了复用重置逻辑？
- [ ] **诊断可见**：高频任务是否保留或接入了 `BattleFrameTrace.Span` 打点以便帧耗时回归对比？
- [ ] **登记归档**：新入口上线后，是否已同步更新本表的功能 ID、允许调用层与状态列？
