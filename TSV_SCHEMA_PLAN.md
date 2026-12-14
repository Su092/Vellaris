# TSV 配置表驱动体系与迁移方案（TSV Schema Plan）

> **文档状态**：重构方案基线（仅输出完整表结构、真实基线样例与校验加载架构，当前不修改业务代码）  
> **设计目标**：将散落在 `SData`、`GunRuntime`、`RunDirector`、`RunState`、`BattleSession`、`BattleEnemy`、`SpecialAmmo`、`BattleWorldRewards`、`TrialLoadout` 及 `配件文案清单.csv` 中的全部游戏数值与文案统一收敛到 **12 张职责单一的 TSV 配置表**，实现“策划改表免改码、导入期强校验、运行时零解析开销”。

---

## 1. 核心设计原则与边界

1. **职责分层（数值进 TSV，资产留 Catalog）**：TSV 仅存储平衡数值、等级倍率、规则参数、显示文案及稳定资源键（`assetKey`）；Unity 的 `Mesh`、`Material`、`AnimationClip`、`Prefab` 引用由 `ContentCatalog`（ScriptableObject）维护，避免在纯文本表中存放脆弱路径或 GUID。
2. **编辑器预编译、运行时零 GC**：战斗热路径**绝不**直接读取 `TextAsset` 或切分字符串。Editor 导入器/构建器将 TSV 校验后编译为强类型只读 `BalanceCatalog.asset`（或二进制快照），运行时通过 `IGameDataCatalog` O(1) 数组/字典索引读取。
3. **行为与数据解耦**：特殊弹道（追踪/引导/回环）、弹种形态（水滴/榴弹/聚焦束/声波/激光/磁力/黑洞/召唤）与槽位规则（全枪/右一/左右各一/复制左槽/接力/双发）仍由强类型策略类实现，TSV 通过 `behaviorId`、`scopeRule`、`stackMode` 选择策略并注入参数。
4. **旧序列化 ID 零破坏兼容**：现有 `S.Core.Part` 枚举在索引 `0..3` 与 `15`（已停用垂舌铃慢波核）存在历史空洞，且 `LongRange (7)` 已从奖励池退役。`Parts.tsv` 显式保留 `legacyEnumId` 列，确保旧场景、预制体 `iconBindings` 与 `eliteChestPool` 序列化引用无需重绑即可无缝映射。
5. **跨区域确定性解析**：所有 TSV 强制采用 **UTF-8（无 BOM 或统一剥离 BOM）**、`\t`（Tab）分隔单值列、`|` 分隔列表/多级模板、`.` 作为唯一小数点，解析器强制指定 `CultureInfo.InvariantCulture`。

---

## 2. 通用字段规范与表头约定

建议采用**双行或三行标准表头**（第 1 行：字段英文名；第 2 行：类型约束；以 `#` 开头的行为注释行，解析器自动跳过）：

| 类型标识 | 解析规则与取值约束 | 示例 |
| :--- | :--- | :--- |
| `id` (`string`) | 非空、ASCII 字母数字与下划线、表内或联合主键唯一、大小写敏感 | `DewCore`、`Map01` |
| `int` / `int>=0` | 32 位整数，容量/等级/次数类字段禁止负数 | `12`、`50` |
| `float` / `prob` | `InvariantCulture` 浮点数；`prob` 严格限制在 `[0, 1]` | `1.65`、`0.005` |
| `bool` | 仅接受 `true` 或 `false`（不接受 `1/0` 混写，防止填表歧义） | `true`、`false` |
| `enum<T>` | 必须精确匹配已注册的 C# 强类型枚举名称 | `Rare`、`RightOne` |
| `flags<T>` | 多选标志使用 `\|` 连接，空值填 `None` | `Body\|Projectile` |
| `key<Table>` | 外键，跨表校验器强制检查目标表存在该主键 | `DewCore` |
| `assetKey` | 资源目录键，校验器强制检查 `ContentCatalog` 中已绑定非空资源 | `Weapon_ThreeHoleFlute` |
| `tierText` | 支持 `{v1\|v2\|v3}` 等级占位模板，导入期自动展开并预生成高亮富文本 | `伤害 +{15\|20\|25}%` |

---

## 3. 完整 12 张 TSV 配置表结构定义

### 3.1 `Player.tsv` —— 玩家基础与控制参数
- **主键**：`id`（默认行 `QingciDefault`）
- **数据来源**：`SData.PlayerDef`、`BattleSession.pickupRadius`、`BattlePlayerView`

| 字段名 | 类型 | 当前基线值 | 说明 |
| :--- | :--- | :--- | :--- |
| `id` | `string` | `QingciDefault` | 玩家配置主键 |
| `maxHp` | `float` | `100` | 初始与最大生命值 |
| `walkSpeed` | `float` | `3.0` | 常态行走速度（米/秒） |
| `sprintSpeed` | `float` | `4.35` | 冲刺移动速度（米/秒） |
| `sprintDuration` | `float` | `0.55` | 单次冲刺持续时间（秒） |
| `sprintCooldown` | `float` | `1.4` | 冲刺冷却时间（秒） |
| `jumpHeight` | `float` | `1.3` | 跳跃高度（米） |
| `gravity` | `float` | `22.0` | 角色垂直重力加速度 |
| `hitGraceSeconds` | `float` | `0.25` | 玩家受击无敌保护时间（秒） |
| `pickupRadius` | `float` | `1.65` | 经验露珠与心形软糖基础吸取半径（米） |

### 3.2 `Weapons.tsv` —— 原生武器核心属性
- **主键**：`id`
- **数据来源**：`GunRuntime.GunStats.For`、`BattlePauseView.WeaponName`、`InstrumentRound`（消除此前 `InstrumentRound` 与 `GunStats` 数值双源并存隐患）

| 字段名 | 类型 | 说明 |
| :--- | :--- | :--- |
| `id` | `string` | 武器核心稳定 ID（`DewCore`、`GrenadeCore`、`FocusCore`、`HornCore`、`SeedCore`、`BellCore`） |
| `displayName` | `string` | 中文武器名（三孔笛枪、青籽短铳、双叉音枪、花冠喇叭枪、荚铃、垂舌铃） |
| `enabled` | `bool` | 是否启用（`BellCore` 当前为 `false`） |
| `slots` | `int` | 激活的枪槽容量（8 ~ 12） |
| `baseDamage` | `float` | 武器基础伤害 |
| `magazine` | `int` | 基础弹匣容量 |
| `reloadSeconds` | `float` | 基础换弹时长（秒） |
| `fireRate` | `float` | 基础每秒击发次数 |
| `defaultAmmoId` | `key<Ammo>` | 获得该武器时槽位 0 默认装配的 1 级弹芯 ID |
| `weaponPrefabKey` | `assetKey` | 关联 `BattleHeldWeapon` 预制体键 |
| `roundAssetKey` | `assetKey` | 关联表现层 `InstrumentRound` 资源键 |

**真实基线样例（`Weapons.tsv`）**：
```tsv
id	displayName	enabled	slots	baseDamage	magazine	reloadSeconds	fireRate	defaultAmmoId	weaponPrefabKey	roundAssetKey
DewCore	三孔笛枪	true	12	18	50	1.50	6.0	DewCore	Weapon_ThreeHoleFlute	Round_WaterDrop
GrenadeCore	青籽短铳	true	8	31	40	2.40	2.0	GrenadeCore	Weapon_SeedPistol	Round_WaterGrenade
FocusCore	双叉音枪	true	10	14	48	1.20	8.0	FocusCore	Weapon_TuningFork	Round_TuningFork
HornCore	花冠喇叭枪	true	11	24	44	1.90	2.5	HornCore	Weapon_FlowerHorn	Round_FlowerHorn
SeedCore	荚铃	true	8	10	60	1.65	9.0	SeedCore	Weapon_SeedPod	Round_SeedPod
BellCore	垂舌铃	false	9	20	40	1.80	2.0	DewCore	Weapon_ClapperBell	Round_ClapperBell
```

### 3.3 `Ammo.tsv` —— 九种弹芯等级基础数值
- **联合主键**：`(id, level)`（每个弹芯 1~3 级共 3 行，9 种弹芯共 27 行）
- **数据来源**：`GunRuntime.Build` 弹种 `switch` 分支

| 字段名 | 类型 | 说明 |
| :--- | :--- | :--- |
| `id` | `key<Parts>` | 弹芯 ID（5 种原生弹芯 + `Gravity`、`Magnet`、`ChargeLaser`、`Palu`） |
| `level` | `int` | 等级（`1`、`2`、`3`） |
| `damageCoeff` | `float` | 相对当前持握武器 `baseDamage` 的基础伤害倍率 |
| `speed` | `float` | 飞行初速度（米/秒；射线/激光类填 `0`） |
| `lifetime` | `float` | 基础飞行寿命（秒；`speed == 0` 时使用 `defaultRange`） |
| `defaultRange` | `float` | 非飞行射线类基础射程（如 `FocusCore`/`ChargeLaser` 为 `48` 米） |
| `ammoCost` | `float` | 单次击发或每段引导基础耗弹量 |
| `baseRadius` | `float` | 碰撞球基础半径（普通弹 `0.085`，`Palu` 投掷球 `0.30`） |
| `behaviorId` | `string` | 发射与飞行策略 ID（`WaterDrop`、`WaterGrenade`、`FocusBeam`、`HornWave`、`QuickSeed`、`GravityOrb`、`MagnetShot`、`ChargeLaser`、`PaluOrb`） |
| `specialParamId` | `key<SpecialAmmo>` | 关联 `SpecialAmmo.tsv` 的专项机制参数行（无专项填 `-`） |

**真实基线样例（`Ammo.tsv` 节选）**：
```tsv
id	level	damageCoeff	speed	lifetime	defaultRange	ammoCost	baseRadius	behaviorId	specialParamId
DewCore	1	1.000	64	0.75	0	1	0.085	WaterDrop	-
DewCore	2	1.500	64	0.75	0	1	0.085	WaterDrop	-
DewCore	3	2.000	64	0.75	0	1	0.085	WaterDrop	-
GrenadeCore	1	0.850	21	3.00	0	3	0.085	WaterGrenade	Grenade_L1
FocusCore	1	0.300	0	0.00	48	1	0.085	FocusBeam	Focus_L1
FocusCore	2	0.400	0	0.00	48	1	0.085	FocusBeam	Focus_L2
FocusCore	3	0.500	0	0.00	48	1	0.085	FocusBeam	Focus_L3
Gravity	1	0.550	32	1.10	0	6	0.085	GravityOrb	Gravity_L1
Magnet	1	0.450	58	1.00	0	1	0.085	MagnetShot	Magnet_L1
ChargeLaser	1	0.020	0	0.00	48	1	0.085	ChargeLaser	Laser_L1
Palu	1	0.360	16	2.50	0	5	0.300	PaluOrb	Palu_L1
```

### 3.4 `SpecialAmmo.tsv` —— 特殊弹种与专项机制参数表
- **主键**：`id`
- **数据来源**：`Shot.FocusBurstRatio`、`Shot.BeamTicks`、`GunRuntime.Trigger`、`BattleSession.GravityWell / GravityRain`、`SpecialAmmo`、`WaterGrenadeRound`、`HornWave`

| 字段名 | 类型 | 说明 |
| :--- | :--- | :--- |
| `id` | `string` | 专项参数主键（如 `Focus_L1`、`Gravity_L1`、`Magnet_L1`、`Laser_L1`、`Palu_L1`、`Horn_Default`、`Grenade_L1`） |
| `mechanism` | `string` | 机制类型（`FocusBurst`、`GravityWell`、`MagnetField`、`ChargeLaser`、`PaluSummon`、`HornWave`、`WaterGrenade`） |
| `duration` | `float` | 效果持续时间（引力场 `3 / 3.5 / 4.5`s；磁极附着敌人 `4 / 5 / 6`s；帕鲁翠鸟 `6 / 10 / 15`s） |
| `tickInterval` | `float` | 伤害或攻击判定周期（引力场 `1.0`s；磁力共鸣与电线 `0.5`s；蓄力激光 `0.1`s；帕鲁射击 `0.75`s） |
| `effectRadius` | `float` | 作用半径或连线距离（引力场 `3.0`m；磁力配对距离 `6.0`m；榴弹爆炸半径 `5.5`m） |
| `primaryRatio` | `float` | 主效果伤害系数（聚焦第 8 击额外倍率 `3.0 / 3.5 / 4.0`；引力每秒跳伤占直击比 `0.30 / 0.45 / 0.60`；磁共鸣 `0.20/0.45`） |
| `secondaryRatio` | `float` | 次级系数（磁力线跳伤比 `0.35/0.45`；蓄力激光满蓄附加总系数 `+0.06`；地形磁极寿命倍率 `0.5`；榴弹硬表面速度保留 `0.5`） |
| `maxCount` | `int` | 数量阈值（聚焦爆发命中数 `8`；蓄力激光点按段数 `5`；满蓄增加段数 `30`；帕鲁同场上限 `3`；喇叭声波最大目标 `5`） |
| `extraParam` | `float` | 扩展物理参数（引力牵引速度 `3.0`；激光满蓄时长 `2.0`s；榴弹重力倍率 `1.35`；声波扩张速度 `0.7`m/s） |

### 3.5 `Parts.tsv` —— 配件主数据与作用域定义
- **主键**：`id`
- **数据来源**：`SData.Part`、`SData.Parts`、`BattleItemChoiceView.GetInfo`、`PartDetailView`

| 字段名 | 类型 | 说明 |
| :--- | :--- | :--- |
| `id` | `string` | 稳定英文主键（与 `Part` 枚举名一致，共 40 项） |
| `legacyEnumId` | `int` | 现有 `Part` 枚举整型值（`4..14`、`16..45`，保障旧序列化资产 100% 兼容） |
| `displayName` | `string` | 中文名称（如 `威能`、`留声`、`双色排簧`、`谢幕礼`、`狩`） |
| `rarity` | `enum<PartRarity>` | `Common`、`Fine`、`Rare`、`Epic`、`Ammo` |
| `isBullet` | `bool` | 是否属于可击发弹芯（5 原生核 + 4 特殊弹为 `true`） |
| `isNativeCore` | `bool` | 是否属于原生枪械核心（仅 5 原生核为 `true`） |
| `inRewardPool` | `bool` | 是否允许出现在升级/宝箱/商店随机池（`LongRange` 为 `false`，其余 39 项为 `true`） |
| `logicScope` | `enum` | 编译器作用域：`Self`、`WholeGunWeapon`、`WholeGunBullets`、`RightBullet`、`BothAdjacentBullets`、`CopyLeftSlot`、`RelayLeftToRight`、`PairRightTwo` |
| `uiScopeDots` | `enum<PartScope>` | UI 卡片圆点图示：`Self`、`RightOne`、`LeftOne`、`RightTwo`、`BothSides`、`WholeGun` |
| `ammoTags` | `flags<AmmoTags>` | `None`、`Body`、`Laser`、`Projectile`、`Summon`、`Sound` |
| `iconKey` | `assetKey` | 配件图标资源键 |
| `textKey` | `key<PartsText>` | 关联 `PartsText.tsv` 的文案主键 |

### 3.6 `PartEffects.tsv` —— 配件等级效果与槽位叠加规则
- **联合主键**：`(id, level)`
- **数据来源**：`GunRuntime.Build` 与 `GunRuntime.Refresh`

| 字段名 | 类型 | 说明 |
| :--- | :--- | :--- |
| `id` | `key<Parts>` | 辅助配件 ID |
| `level` | `int` | 等级（`1`、`2`、`3`） |
| `stackMode` | `enum` | 同种多件叠加策略：`Multiply`（乘算）、`Add`（加算）、`FirstWins`（首件生效，如散射/弹道）、`LastWins`（末件覆盖，如蓄力/积能/回旋/节流） |
| `damageMul` | `float` | 伤害乘区（默认 `1`，如 `Amplifier` `1.15/1.20/1.25`、`Homing` `0.70/0.80/0.90`） |
| `speedMul` | `float` | 弹速乘区（默认 `1`，`Accelerator` `1.30/1.45/1.60`） |
| `radiusMul` | `float` | 体积半径乘区（默认 `1`，`Caliber` `1.20/1.35/1.50`） |
| `areaMul` | `float` | 范围乘区（默认 `1`，`Area` `1.30/1.60/1.90`） |
| `durationMul` | `float` | 持续时间乘区（默认 `1`，`Duration` `1.20/1.40/1.60`） |
| `lifetimeMul` | `float` | 射程寿命乘区（默认 `1`，`Lifetime` `1.40/1.60/1.90`） |
| `spreadMul` | `float` | 散布角度乘区（默认 `1`，`Concentration` `0.70/0.60/0.40`） |
| `magazineMul` | `float` | 武器弹容乘区（默认 `1`，`Magazine` `1.20/1.30/1.40`） |
| `reloadSpeedMul` | `float` | 武器换弹速度乘区（默认 `1`，`QuickReload` `1.10/1.20/1.30`） |
| `fireRateMul` | `float` | 武器射速乘区（默认 `1`，`FireRate` `1.15/1.30/1.45`） |
| `costMul` | `float` | 耗弹乘区（默认 `1`，`Overload` `1.30`、`Economy` `0.85/0.70/0.50`） |
| `fixedCost` | `int` | 固定耗弹覆写（默认 `0` 表示不覆写；`Throttle` 填 `1`） |
| `pellets` | `int` | 散射弹丸数（默认 `1`；`Scatter` 填 `3`） |
| `sidePelletScale` | `float` | 侧翼弹丸伤害比例（`Scatter` `0.45/0.50/0.55`） |
| `burstCount` | `int` | 连发次数（默认 `1`；`Burst` 填 `2/3/4`，与 `Charge` 互斥时由 `Charge` 覆盖回 `1`） |
| `pierceAdd` | `int` | 穿透增加次数（`Pierce` `1/2/3`） |
| `trajectoryId` | `string` | 弹道改写策略（`-`、`Homing`、`Guidance`、`Orbit`） |
| `orbitSpeed` | `float` | 回环线速度（`Orbit` `6/10/15` 米/秒） |
| `chargeBonus` | `float` | 满蓄额外伤害加成（`Charge` `1.50/1.80/2.50`，对应总倍率 `250%/280%/350%`） |
| `chargeTickFee` | `float` | 蓄力每 0.1s 耗弹系数（`Charge` `0.20/0.18/0.16`） |
| `lightningRatio` | `float` | 跳电附加伤害系数（`Lightning` `0.50/0.65/0.80`） |
| `blastRatio` | `float` | 爆炸附加伤害系数（`Blast` `0.30/0.40/0.50`） |
| `burnRatio` | `float` | 余烬每跳伤害系数（`Burn` `0.08/0.14/0.20`） |
| `freezeRatio` | `float` | 寒冰满层爆发伤害系数（`Freeze` `1.50/1.80/2.10`） |
| `plagueMaxHpRatio` | `float` | 毒孢子每秒每层最大生命伤害比（`Plague` `0.001/0.002/0.003`） |
| `returnRatio` | `float` | 回旋返射伤害比例（`ReturnShot` `0.60/0.70/0.80`） |
| `relayValue` | `float` | 联动参数（`ImpactRelay` 伤害倍率 `0.85/1.00/1.15`；`KillRelay` 触发概率 `0.60/0.70/0.80`；`TwinCast` 耗弹倍率 `1.50/1.35/1.20`；`Alternation` 合算倍率 `0.80/0.90/1.10`） |

### 3.7 `PartsText.tsv` —— 配件多级文案模板表（替代原 `配件文案清单.csv`）
- **主键**：`id`
- **优化点**：导入期由 `BalanceBuilder` 直接将 `{v1|v2|v3}` 展开为 1~3 级纯文本与 `<color=#943B59>` 数值高亮富文本两套缓存，消除运行时 `PartTextCatalog` 字符流解析与 `BattleItemChoiceView.BindCard` 每次绑卡的 `Regex.Replace` 开销。

| 字段名 | 类型 | 示例 |
| :--- | :--- | :--- |
| `id` | `key<Parts>` | `Scatter` |
| `verifyName` | `string` | `散射`（仅作策划核对列，跨表校验与 `Parts.tsv.displayName` 一致） |
| `tag` | `string` | `多重 · 弹道` |
| `template` | `tierText` | `以20°的角同时发射三枚子弹，额外的子弹造成{45\|50\|55}%伤害，子弹消耗+{45\|35\|25}%。` |

### 3.8 `Statuses.tsv` —— 元素异常与控制状态参数表
- **主键**：`id`
- **数据来源**：`BattleEnemy.ApplyStatus / TickStatus / SlowFor`、`InstrumentProjectile.AdvanceFan`

| 字段名 | 类型 | 当前基线值 | 说明 |
| :--- | :--- | :--- | :--- |
| `id` | `string` | `Burn` / `Plague` / `Freeze` / `BellSlow` | 状态唯一标识 |
| `baseDuration` | `float` | `3.0` / `6.0` / `5.0` / `2.0` | 基础持续秒数（受 `Shot.Duration` 乘区放大） |
| `tickInterval` | `float` | `0.5` / `1.0` / `0` / `0` | 周期结算间隔（秒；控制类填 `0`） |
| `maxStacks` | `int` | `1` / `999` / `10` / `1` | 叠层上限或触发阈值（寒冰满 `10` 层触发冰冻） |
| `controlDuration` | `float` | `0` / `0` / `2.5` / `2.0` | 触发后的硬控或减速时长（寒冰冰冻 `2.5`s） |
| `moveSpeedScale` | `float` | `1.0` / `1.0` / `0.0` / `0.5` | 对敌人移速的乘算系数（冰冻 `0`，垂舌铃减速 `0.5`） |

### 3.9 `Enemies.tsv` —— 敌人角色原型与模型绑定表
- **主键**：`id`
- **数据来源**：`RunDirector.SpawnHealth`、`BattleEnemy.Init / Impact / Hit`、`BattleSession.roster`

| 字段名 | 类型 | 说明 |
| :--- | :--- | :--- |
| `id` | `string` | 敌人原型 ID（如 `Clamp_Normal`、`FinwheelSoft_Ranged`、`BoulderSoft_Bomber`、`HookcapTripod_Elite`、`FinwheelFins_Elite`、`BoulderPlated_Boss` 等 10+ 项） |
| `role` | `enum<EnemyRole>` | `Melee`、`Ranged`、`Bomber` |
| `tier` | `enum` | `Normal`、`Elite`、`Boss` |
| `drawWeight` | `int` | 同池抽取权重（当前代码中非远程为 `2`，远程为 `1`） |
| `baseHp` | `float` | 基础生命值（普通近战/远程 `84`，自爆 `64`，精英 `145`，Boss `1250`） |
| `baseDamage` | `float` | 基础攻击伤害（普通 `8`，自爆 `18`，精英 `13`，Boss `22`） |
| `moveSpeed` | `float` | 基础移速（普通 `2.75`，精英 `2.4`，Boss `2.8`，自爆 `3.3`；实际乘 `locomotionPace = 0.85`） |
| `attackReach` | `float` | 触发攻击距离（远程 `15.0`m，自爆 `2.1`m，自爆判定半径 `3.2`m，近战 `radius + 1.05`m） |
| `attackCooldown` | `float` | 攻击收招后冷却（远程 `1.55`s，近战 `0.55`s） |
| `strafeMin` / `strafeMax` | `float` | 远程射击后横向游走时长区间（`0.70` ~ `1.35`s） |
| `knockbackDist` | `float` | 受击击退距离（普通 `1.15`m，精英 `0.65`m，Boss `0.32`m） |
| `modelScale` | `float` | 基础缩放（普通 `1.3`，精英 `1.8`，精英额外体积系数 `1.118689`） |
| `hoverHeight` | `float` | 离地悬飞高度（地面怪 `0`，`Foldwing` 约 `1.6~1.9`m） |
| `impactNormTime` | `float` | 攻击动画归一化命中帧时点（默认 `0.5`） |
| `modelKey` / `animGroupKey` | `assetKey` | 关联 `ContentCatalog` 中的 FBX 模型与 `Walk/Attack/Hit/DeathBurst` 动画组键 |

### 3.10 `SpawnRules.tsv` —— 地图波次与威胁增长表
- **主键**：`mapId`
- **数据来源**：`RunDirector.SpawnRules` 与 `RunDirector` 试炼修正参数

| 字段名 | 类型 | `Map01` 基线值 | 说明 |
| :--- | :--- | :--- | :--- |
| `mapId` | `string` | `Map01` | 地图模式主键 |
| `startCount` / `endCount` | `int` | `2` / `7` | 开局与满压每波尝试刷出的普通怪数量 |
| `startCap` / `endCap` | `int` | `14` / `72` | 开局与满压场上普通怪存活上限 |
| `startInterval` / `endInterval` | `float` | `2.4` / `1.0` | 开局与满压波次间隔（秒） |
| `rampSeconds` | `float` | `480` | 威胁度 `Pressure` 从 `0` 线性升至 `1` 的时长（秒） |
| `hpThreatBonus` | `float` | `0.8` | 满威胁生命加成系数（最高 `1 + 0.8 = 1.8` 倍） |
| `dmgThreatBonus` | `float` | `0.4` | 满威胁伤害加成系数（最高 `1 + 0.4 = 1.4` 倍） |
| `firstEliteAt` | `float` | `240` | 首只精英入场时间（秒） |
| `eliteInterval` | `float` | `90` | 后续精英间隔（秒；默认 `240s / 330s / 420s`） |
| `bossAt` | `float` | `480` | Boss 入场时间（秒） |
| `nearRadius` / `farRadius` | `float` | `20` / `21` | 围绕玩家的刷怪环带内外半径（米） |
| `trialHpMul` / `trialEliteIntervalMul` | `float` | `2.0` / `0.5` | 流派体验（Trial）模式的生命倍率与精英间隔倍率 |

### 3.11 `EconomyAndWorld.tsv` —— 经验成长、掉落、商店与交互点刷新表
- **主键**：`id`（默认行 `DefaultArena`）
- **数据来源**：`RunState`、`RunState.ShopStock`、`BattleSession`、`BattleWorldRewards`

| 字段分组 | 关键字段与当前基线值 |
| :--- | :--- |
| **经验与容量** | `maxLevel=20`、`xpQuadA=2`、`xpLinearB=5`、`xpConstC=8`（对应 `2L²+5L+8`）、`bagCapacity=15`、`gunLimit=2`、`maxPartLevel=3` |
| **击杀经验** | `normalXp=8`、`eliteXp=48`、`bossXp=80`、`chestOpenXp=120` |
| **心形软糖** | `normalHeartChance=0.005`（0.5%）、`eliteGuaranteedHeart=true`、`heartHealRatio=0.50`（恢复 50% 最大生命） |
| **水源点数** | `normalWaterLow=1`、`normalWaterHigh=2`、`normalWaterLowProb=0.70`、`eliteWater=10`、`bossWater=25`、`chestOpenWater=15` |
| **精英宝箱** | `chestPartOffers=4`、`chestIncludeUnownedGun=true`、`chestRarityUpgradeSteps=1`、`chestMaxQuota=2` |
| **水源商店** | `shopSpawnInterval=150`s、`shopSlots=5`、`shopRefreshCost=8`、`priceCommon=18`、`priceFine=27`、`priceAmmo=36`、`priceRare=42`、`priceEpic=63` |
| **共鸣升级台** | `firstStationMin=20`s、`firstStationMax=25`s、`checkIntervalMin=6.4`s、`checkIntervalMax=9.6`s、`weibullScale=67.2`s、`weibullPower=5.0`、`guaranteeAt=86.4`s |

### 3.12 `Trials.tsv` —— 流派体验预设配置表
- **主键**：`id`
- **数据来源**：`TrialLoadout.All`（7 套满级预设）

```tsv
id	name	weaponId	partLevel	description	slotParts
Trial_MagnetFan	扇面磁网	SeedCore	3	扇射三枚异极交替的磁弹，露珠直击阵线中央。	TwinCast|Scatter|Area|Magnet|DewCore|FireRate
Trial_FireGrenade	燃烬花火	GrenadeCore	3	蓄力把水冠弹打进怪群，落地成片点燃，命中接射火种露珠。	Charge|Burn|GrenadeCore|ImpactRelay|Burn|DewCore|Duration
Trial_SporeEcho	孢潮回声	SeedCore	3	每枪四连发穿透荚籽，伴随一道带毒音浪；沿怪群纵深叠毒。	TwinCast|Burst|Plague|SeedCore|Plague|HornCore|Pierce|Magazine
Trial_FrostDuet	冰棱合奏	FocusCore	3	四连冰露与聚焦光束轮射，对准同一目标积满十层霜冻。	Alternation|Burst|DewCore|FocusCore|Freeze|FireRate
Trial_Starfall	四重星落	GrenadeCore	3	引力场击杀敌人时有80%概率在其四周依次落下四枚引力弹。	Overload|Gravity|KillRelay|Burst|Gravity|Area
Trial_FireSentry	引火哨队	DewCore	3	朝地面散射部署帕鲁。伙伴扇射火种、跳电，命中再射荚籽。	Scatter|Burn|Lightning|Palu|ImpactRelay|SeedCore
Trial_ThunderLoom	雷光织梭	FocusCore	3	蓄力后松开，光束持续命中时跳电，并从命中点接射正负交替的磁力弹。	Lightning|ChargeLaser|ImpactRelay|Magnet|Magazine|QuickReload
```

---

## 4. 三级自动化校验体系（Schema / Cross-Table / Compatibility）

1. **单表结构与域值校验（Schema Validator）**
   - UTF-8 编码合法性、表头列名精确匹配、每行 `\t` 分隔列数严格一致（精确报出文件名与行号）。
   - 主键 / `(id, level)` 联合主键非空且无重复；`level` 连续覆盖 `1..3`。
   - 数值使用 `InvariantCulture` 解析，禁止千分位逗号、`NaN`、`Infinity`；概率字段必须在 `[0, 1]`，时间/速度/容量/半径禁止非法负数。
2. **跨表引用完整性校验（Reference Validator）**
   - `Weapons.tsv.defaultAmmoId` 必须存在于 `Ammo.tsv` 且 `Parts.tsv.isBullet == true`。
   - `Ammo.tsv.specialParamId` 若非 `-`，必须存在于 `SpecialAmmo.tsv`；`behaviorId` 必须在策略工厂注册表中存在。
   - `Parts.tsv.textKey` 必须存在于 `PartsText.tsv`，且 `PartsText.tsv.template` 中的 `{a|b|c}` 占位组必须恰好包含 3 段。
   - `Trials.tsv` 的 `weaponId` 必须为启用武器，且 `slotParts` 长度不得超过该武器的 `slots` 上限，所有配件 ID 必须存在于 `Parts.tsv`。
   - 所有 `*Key` 资源键必须在 `ContentCatalog.asset` 中能解析到非空 Unity 资源。
3. **行为快照兼容校验（Snapshot Parity Validator）**
   - 校验所有现有 `S.Core.Part` 枚举值均能在 `Parts.tsv.legacyEnumId` 中双向唯一映射。
   - 在 EditMode 测试中，对全部 5 把武器 × 39 种配件 × 7 套 `TrialLoadout` 运行“旧硬编码 `GunRuntime` vs 新 `BalanceCatalog` 驱动”，断言单发伤害、耗弹、射速、弹容、连发、穿透与接力链 **100% 数值零误差**。

---

## 5. 导入编译与运行时读取流水线

```text
Assets/_Game/Data/Balance/*.tsv
        │  (Editor AssetPostprocessor / 菜单 Tools -> Balance -> Validate & Build)
        ▼
  [TsvTableReader] ──► [BalanceValidator (单表 + 跨表 + 资源键校验)]
                                │ (校验失败则阻断打包并打印精确行号/列名错误)
                                ▼
                  [BalanceCatalogBuilder] (预展开 PartsText 富文本高亮)
                                │
                                ▼
          Assets/_Game/Res/Data/BalanceCatalog.asset (只读类型化资产)
                                │
                                ▼ (开局 GameDataBootstrap 一次性注册，无运行时字符串解析)
                     IGameDataCatalog (O(1) 只读查询)
```

---

## 6. 渐进迁移顺序与回退机制

1. **批次 A（零风险文本与静态常量）**：先上线 `PartsText.tsv`（替代 `配件文案清单.csv`）与 `Player.tsv`、`Trials.tsv`。
2. **批次 B（武器与配件构筑核心）**：上线 `Weapons.tsv`、`Ammo.tsv`、`SpecialAmmo.tsv`、`Parts.tsv`、`PartEffects.tsv`、`Statuses.tsv`，用自动化快照测试锁死 7 套试炼与全配件组合输出。
3. **批次 C（敌人、波次与局内经济）**：上线 `Enemies.tsv`、`SpawnRules.tsv`、`EconomyAndWorld.tsv`，统一 `InstrumentRound` 与 `BattleSession.roster` 的表现绑定。
4. **双源对比开关**：迁移过渡期保留 `BalanceSourceMode { LegacyHardcoded, TsvCatalogWithParityAssert, TsvCatalogOnly }`，在开发期开启 `TsvCatalogWithParityAssert` 实时比对新旧计算结果，确认全场景稳定后切换至 `TsvCatalogOnly` 并移除旧魔法数。
