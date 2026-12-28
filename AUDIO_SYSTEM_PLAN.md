# 音效管理系统开发方案

2026-12-28 · Unity 6000.6.4f1 · 首版已接入 · [使用与验收记录](AUDIO_SYSTEM.md)

**首版目标**　在靶场验证青鳍哨的两种视角，在 Map01 验证移动、怪群预警、拾取、升级选卡和草甸环境声。战斗再密集，也应听清自己的开火与附近的自爆预警。进入选卡后只保留音乐、降低音量的环境声和奖励界面反馈。音效关闭或资源缺失时，战斗结果与存档保持一致。

沿用 Unity 原生音频、现有设置和场景音乐。给短音效和环境声增加统一入口、预先建立的音源池、按事件调节的配置及检查工具。首版无需迁移音乐、引入中间件、增加设置页或移动 WAV。

| 评审材料 | 用途 |
|---|---|
| [音频资产登记表](AUDIO_ASSET_REGISTRY.md) | 已入库素材、命名、GUID、暂缓和留静范围 |
| [SfxEvents.tsv](Assets/_Game/Resources/Balance/SfxEvents.tsv) | 15 个事件、17 条播放规则、37 个文件的逐项映射及试调值 |
| [SfxBuses.tsv](Assets/_Game/Resources/Balance/SfxBuses.tsv) | 各组音源数、不同游戏状态下的音量倍率和淡化时间 |
| [通用功能登记表](COMMON_FUNCTION_REGISTRY.md) · [工程实施记录](IMPLEMENTATION_REPORT.md) | 已有入口、分层、生成资产和回归规范 |

两张 TSV 已迁入正式目录。参数维护、试听、生成目录和复现测试的步骤见[维护指南](AUDIO_SYSTEM.md)。

## 1. 范围与约束

- 已有 [SettingsRuntime](Assets/_Game/Scripts/UI/SettingsRuntime.cs) 管理全局音量和后台静音，[SettingsAudioChannel](Assets/_Game/Scripts/UI/SettingsAudioChannel.cs) 负责音乐与音效分流，[SceneMusicPlayer](Assets/_Game/Scripts/UI/SceneMusicPlayer.cs) 用两个音源交叉淡化 12 首场景音乐。保留 1.35 秒过渡、Boss 切换和暂停时音乐继续的行为。
- 已核对 [Res/Audio](Assets/_Game/Res/Audio) 下 37 个 WAV 与登记表的路径、GUID、帧数及导入配置。母版均为 48 kHz、24 位、双声道，总时长 22.653 秒。按解码后每声道每采样 4 字节估算，样本约占 8.30 MiB，实际内存和首次加载耗时以目标平台 Profiler 为准。
- 当前只有青鳍哨有武器发射音。其余 11 把武器不借用青鳍哨。草甸环境与草地脚步首版仅启用在 Map01，靶场可验证射击和翻滚。其余地图仍接入已有通用事件。
- `hit.ink` 对应敌人死亡爆墨。普通命中、暴击、打地打墙、护铃、玩家受伤、护盾 6 组共 12 条继续暂缓。换弹、切枪、切换射击模式、跳跃、切换视角 5 项保持留静。后续扩到登记表规划的 66 组时按批次加规则与验收样例。
- 现有纯 C# 程序集 `S.Gameplay.Domain` 和 `S.Gameplay.Flow` 保持无 Unity 音频依赖。播放成功与否不参与伤害、弹药、经验、掉落、奖励或存档判定。音效使用独立随机数，禁止消耗战斗与奖励的随机序列。

## 2. 模块与数据流

```text
BattleSession / BattlePlayerView / BattleEnemy / BattlePickup / BattleItemChoiceView
    → BattleSession.Sounds 传入事件、位置、阶段和来源
    → SfxRuntime 校验当前会话、状态、距离、冷却及并发
    → SfxVoicePool 选取空闲音源或替换低优先级声音
    → AudioSource + SettingsAudioChannel → AudioListener

两张 TSV + Res/Audio 原文件 → 编辑器校验、生成 SfxCatalog.asset
    → ContentCatalog 加载一次 → SfxRuntime 以索引取规则和 AudioClip
```

| 模块 | 职责与边界 |
|---|---|
| `Scripts/Infrastructure/Audio/Sfx.cs` | 业务唯一播放入口。提供强类型 ID 和值类型请求。调用者只传语义、世界位置、必要的序号或来源，不查路径、不选音源、不重试。未初始化或关闭时安全返回。 |
| `SfxRuntime`、`SfxVoicePool` | 与 `SceneMusicPlayer` 一起由 `SettingsRuntime.Startup` 挂在常驻对象上。负责预热、分配、回收、环境循环和计数。复用现有监听器，避免在每个场景或敌人上加音源。 |
| `SfxCatalog`、`SfxCatalogBuilder` | 运行时只读配置及编辑器生成器。通过 [ContentCatalog](Assets/_Game/Scripts/Infrastructure/Content/ContentCatalog.cs) 增加独立音频访问方法，避免加载音频时连带预热战斗模型。 |
| 战斗与 UI 适配代码 | 只在游戏动作成立、动画跨过标记或页面状态实际变化时产生请求。自爆进度归敌人，卡牌进度归选卡视图，环境循环归当前战斗会话。音频层不另开计时器推断这些动作。 |
| `Scripts/Editor/Audio/` | 提供目录生成、只读校验、单条试听与 Play Mode 回归。将只读校验接入现有 `BalanceRegressionCheck.RunEditSuite` 和构建前检查。 |

战斗会话持有一个 Sfx 实例，迟到的上一局回调会被忽略。

```csharp
game.Sounds.Play(SfxId.RollStart);
game.Sounds.PlayAt(SfxId.Ranged, muzzlePosition);
game.Sounds.Play(SfxId.CardReveal, cardIndex);  // 从 0 开始
game.Sounds.Warn(owner, beatIndex, position, secondsToRelease);
```

会话以 Sfx 对象身份隔离。来源令牌包含敌人实例与 `SpawnVersion`。每轮自爆再带攻击序号。需要中止时只取消对应来源的预警，保留已释放的爆炸尾音。普通空间音记录触发位置，不长期持有敌人的 Transform。

### 配置发布流程

1. 两表位于 `Assets/_Game/Resources/Balance/`，复用 [TsvTable.Parse](Assets/_Game/Scripts/Core/Domain/Balance/TsvTableReader.cs) 的表头、注释和唯一键规则。现有 `TsvBundle` 固定列出玩法表，单放文件不会自动纳入构建。音频单独生成目录，在 `BalanceParityCheck` 显式调用音频校验，保持现有玩法目录与存档结构不变。
2. `Tools/Audio/Validate & Build SFX Catalog`。按表中相对路径解析 `Assets/_Game/Res/Audio/`，通过编辑器取得直接的 `AudioClip` 引用。先在内存完成校验，再更新 `Assets/_Game/Resources/Audio/SfxCatalog.asset`，保留资产 GUID。源表、WAV、生成资产及各自的 `.meta` 同步提交。
3. 目录保存结构版本、规范化表内容指纹、按顺序的音频引用与导入依赖标识。`Tools/Audio/Check SFX Catalog` 做只读比对，规则错误给出表名和行号，路径或导入异常会指出文件，目录过期会阻止构建并提示重建。保留现有音乐检查。
4. 首版在首场战斗初始化时同步预热一次，放在 `BattleSession.InitializeSession` 读档与首次界面回调之前。确认关卡接收成功且没有待重试的转场后，才绑定新会话。只加载 `Resources` 内的目录及其直接依赖。后续进图复用，不在开火、拾取或 UI 动画中加载文件。首次加载成本单独计时，超出目标时再将预热前移到加载页，保留编辑器直进战斗的路径。
5. 运行时找不到目录时关闭本次音效服务，缺单条时仅跳过该条。每个错误键只报告一次。音频初始化失败不得中止 `RunContext.Accept`、场景加载和存档恢复。

### 表字段约定

- `id` 是唯一播放规则键，`eventId` 对应原登记表，`selector` 区分机架及视角、翻滚阶段或地表。空选择条件写 `-`。组合键唯一，生成目录时转换到强类型索引。两种视角共用 `fire.main`，两个动作阶段共用 `move.roll`，共 17 条。
- `clips` 为以 `|` 分隔的相对路径。`Single` 与 `Loop` 各 1 条。`Variant` 从同一规则内的连续编号中抽取，候选多于一个时排除上一次实际播放的文件。`Sequence` 只接受显式序号，越界丢弃并计数。保留 Beat01–04 和 Card01–03 的固定次序。
- `markers` 为自爆攻击释放前的归一化时刻，必须递增、数量匹配且位于 [0, 1)。卡牌时刻取界面实际动画参数。音量 `gain` 在 [0, 1]，音高倍率必须为正且下限不大于上限。预警、奖励与卡牌不随机变调。
- `bus` 必须对应分组表。`priority` 越小越重要。`maxVoices` 为规则并发上限，不能超过组容量。`cooldownSec` 为同规则最小播放间隔，0 表示不做时间限流。距离均为 0 表示 2D，否则按米设置近远距离，要求远端大于近端。初始值均待实机试听。

## 3. 15 组事件接入清单

下面列出每组的唯一业务来源。文件链接对应当前工程，代码位置以方法名为准。规则是否被限流由音频层单独决定。

| 事件 ID | 文件数 | 触发点及判定 |
|---|---:|---|
| `amb.grass` | 1 | [BattleSession](Assets/_Game/Scripts/Battle/BattleSession.cs) 初始化成功且活动战斗场景为 `SceneFlowService.ArenaName("Map01")` 时启动一个 2D 循环。排除靶场、开始房间与行走测试。Boss 音乐切换不重启环境声。 |
| `fire.main` | 8 | `BattleSession.FireGroup` 中与 `playerView.PlayShot` 同步，每组一次。取 `Catalog.GetWeapon(EquippedFrame).WeaponAssetKey` 匹配 [青鳍哨](Assets/_Game/Resources/Balance/Weapons.tsv)，按 [BattlePlayerView.ThirdPerson](Assets/_Game/Scripts/Battle/BattlePlayerView.cs) 选 1P 或 3P 各四选一。两者首版均为本机 2D 反馈，避免越肩相机碰墙时音色或响度跳变。 |
| `move.contact` | 4 | `BattlePlayerView.LateUpdate` 在 `locomotion.Advance` 后读 [StrideCycles](Assets/_Game/Scripts/Player/QingciLocomotion.cs)。每半个步态周期跨过一次着地点才申请播放。要求 Map01、接地、有效水平位移且未翻滚。腾空、顶墙静止、暂停和传送时同步游标，恢复不补拍。 |
| `move.roll` | 4 | [LandscapeWalkTest.Walk](Assets/_Game/Scripts/Player/LandscapeWalkTest.cs) 通过移动和冷却判定后发起势音。展开跟随 [QingciRoll.Show](Assets/_Game/Scripts/Player/QingciRoll.cs) 中展开起点，复用归一化进度 0.845，按当前 0.65 秒翻滚约为第 549 毫秒。两阶段各二选一，跨帧只触发一次。 |
| `enemy.melee` | 2 | [BattleEnemy.Impact](Assets/_Game/Scripts/Battle/BattleEnemy.cs) 的近战角色到达挥击释放点时播放，位置为 `Aim`。挥空也有挥击声，命中与扣血不另触发。 |
| `enemy.shot` | 2 | 同一方法远程分支可见性检查通过并调用 `BattleProjectile.Launch` 后，取实际枪口 `start`。射线被挡时不播。 |
| `enemy.warn` | 4 | `BattleEnemy.Update` 中自爆敌人进入攻击时起第一拍，后续按同一轮攻击的释放进度播放固定四拍，详见下文。 |
| `enemy.blast` | 1 | `Impact` 的 Bomber 分支实际释放时播一次，先结束本轮预警，再执行原有爆炸结算。提前被击杀、清场和回池均不产生爆炸音。 |
| `hit.ink` | 2 | `BattleEnemy.UpdateDeath` 清掉 `splashPending` 并调用 `EnemyInkSplash.Spawn` 时一次。仅玩家击杀产生的死亡爆墨，需记录 `Die(playerKill)` 原因并在复用时清除。自爆不叠加爆墨音，不跟粒子数量重复。 |
| `pickup.xp` | 2 | [BattlePickup.CollectAndRelease](Assets/_Game/Scripts/Battle/BattlePickup.cs) 真实回收露珠时申请一次。完成 `Session.Collect` 后若已进入升级界面则让位给升级音。宝箱经验、软糖、磁铁和测试直接加经验均不发露珠音。 |
| `reward.level` | 1 | 由 `BattleSession.Collect` 与 `OpenChestReward` 共用的 `AddExperience` 比较 `Run.AddXp` 前后的 `Run.Level`，有提升则置会话内待提示标志。下一次 `BeginReward(Level)` 消费一次，先于卡牌入场。一次连升多级只响一次。宝箱发放经验时延至真正的升级选卡。 |
| `card.reveal` | 3 | [BattleItemChoiceView.BeginEntrance / DrawEntranceAndFloat](Assets/_Game/Scripts/UI/BattleItemChoiceView.cs) 按有效卡位顺序播 Card01、02、03。每轮入场独立记录已播卡位。 |
| `card.select` | 1 | `BeginChoice` 通过阶段、下标、背包空间和回调校验，选中有效卡并进入 Choosing 时一次。无效点击、双击和跳过不触发。 |
| `card.fly` | 1 | `DrawChoice` 中有选中卡和徽章，首次跨过 `SuctionDuration` 开始飞行时一次。 |
| `card.exit` | 1 | 约定用于跳过或关闭普通三选一，在 `BeginChoice(-1)` 被接受时一次。正常选中走选择与飞入音，外部隐藏、卸载和 `OnDisable` 静默。 |

### 三处容易产生重复或错位的时序

**射击**　`FireGroup` 是成功发射的边界。三连发如果分三次成功出膛则申请三次。单次多弹丸、`ExtraShots`、额外流星、激光持续帧、伙伴跟射均不额外申请。按键被拦截、空仓或装填中不响。匹配当前武器机架，换弹芯不改变机架音。

**自爆**　设释放时刻为 `spec.attack.length × spec.impactTime`。当前八张地图的 BoulderSoft 取 1.625 秒和 0.5897，释放约在第 958 毫秒。四拍位于释放前进度 0%、32%、59%、81%，约为 0、307、565、776 毫秒。四段素材分别长 212、189、170、155 毫秒，第四拍在爆炸前约 27 毫秒结束。保留原始的逐拍增强。若动画变更，按实际释放进度重算。

- 在 `attacking = true` 的新攻击分支启动。受击动作结束时会再次调用 `Play(spec.attack, interruptedClipAge)`，不能把通用 `Play` 当作新一轮。受击、冻结和暂停期间不推进攻击音序，死亡或清场取消当前预警。
- 使用攻击进度跨阈值判定。卡顿跨过多拍时只发最近一拍并消费之前的拍点，已到释放点则直接爆炸。读档按 `saved.attackAge` 和 `resolved` 跳过已发生的拍点，回池时清除游标，旧请求不能作用于新的 `SpawnVersion`。

**升级选卡**　[BattleMenus.SyncItemChoice](Assets/_Game/Scripts/Battle/BattleMenus.cs) 会重复调用 `Show`。用当前奖励批次与卡位记录发声状态，同一份 offers 的图标、文案和背包刷新不重置。普通升级专用，精英宝箱与 Boss 奖励共用部分视图逻辑，须检查 `RewardSource.Level` 和 `chestSession`。

- 使用 `motionTime` 与实际 `enterStagger`，当前预制体的三个起点为 0、90、180 毫秒，第一张在入场当帧播。卡牌自然浮动不重复触发。选择后以实际 `SuctionDuration` 为准，当前为 600 毫秒。保持 UI 的非缩放时间。
- 提前跳过时取消剩余出牌，已播出牌短淡出。连续升级产生新 offers 时开启新的出牌批次。读档恢复待选面板时抑制历史升级与入场音，之后的真实选择可以发声。所有标志只存会话内，避免写入存档。

## 4. 声部、音量与暂停策略

[项目音频设置](ProjectSettings/AudioManager.asset) 配置了 32 个真实声部和 512 个虚拟声部。按真实声部做预算。下表为首版上限，分组负责并发和状态管理，所有新增组仍归用户设置中的「音效音量」。

| 分组 | 音源数 | 满载处理 |
|---|---:|---|
| 现有 Music A/B | 2 | 保留交叉淡化空间，独立走音乐音量 |
| Player | 5 | 优先开火与翻滚，拾取次之，脚步最先让位。切换视角前后的射击合计最多 3 声 |
| World | 9 | 近战、射弹、死亡爆墨共享，同类同帧取近处，远处或低优先级先让位 |
| Danger | 4 | 专供自爆预警及爆炸。近处威胁优先，同一攻击最多一段预警在播 |
| UI | 6 | 容纳升级、三张卡与选择反馈。旧批次出牌尾音优先让位 |
| Ambience | 1 | 仅当前地图单实例，离场淡出后释放 |
| 余量 | 5 | 留给其他场景音源和平台差异，首版不分配 |
| **总计** | **32** | **24 个短音源 + 1 个环境音源 + 2 个音乐音源 + 5 个余量** |

### 请求到回收

1. 校验会话、状态、有效素材与序号。2D 用于玩家、UI、环境。3D 用于敌人，使用当前监听器位置，线性衰减、关闭多普勒，在远端距离外直接丢弃。第三人称近身自爆要验证越肩相机位置不会让声音过弱。
2. 玩家与 UI 请求当帧处理。普通敌人同帧同规则只保留最近候选，在本帧末执行一次。以游戏时间检查战斗冷却，以非缩放时间管理 UI 和淡化。露珠间隔 70 毫秒、爆墨 55 毫秒、近战 45 毫秒、射弹 35 毫秒。冷却从实际获准播放开始，超出的请求不排队。
3. 先检查单条并发，再检查分组容量。满额时仅在允许的范围内替换。普通规则按优先级、距离、已播放时长排序，受保护的新开火可以替换最老开火。危险组先比较威胁距离，同距优先预警，再看剩余释放时间。当前攻击转爆炸先释放自己的预警。低价值声音不能占用其他组。
4. 每个槽位同一时间播放一个 clip，用 `AudioSource.clip + Play()` 实现独立停止、统计、淡化和抢占。预热后禁止逐次创建 GameObject、协程、临时数组或字符串键。播放结束或取消后归还槽位，重置 clip、循环、音高、距离、空间混合、位置、淡化、优先级、来源和代号。
5. 批量播放时检查总输出和辨识度。样本峰值实测 1P 开火约 −8 dBFS、草地脚步约 −24 dBFS、自爆四拍从 −19 增至 −13 dBFS。表内增益以这些素材差异为起点，保留预警的强弱关系。Danger 组中同帧、同规则、同拍点的声音按同时播放数均分增益，仍分别计算 3D 方位和衰减。终值待耳机和外放复听。

### 设置与状态

每个新音源先设 `volume = 1`，再挂 `SettingsAudioChannel` 并设为音效。该组件在 `Awake` 缓存初始音量，池化复用时统一通过 `SetFade(事件增益 × 分组倍率 × 包络)` 应用变化。禁止在别处重复乘主音量或覆盖组件的音量。现有设置保存后生效，返回放弃草稿。后台静音继续由 `AudioListener.volume` 处理。

| 时机 | 规则 |
|---|---|
| Playing | 允许战斗请求，Map01 环境声淡入。靶场不启动地图环境声 |
| Pause / Bag / Shop / Contract / Upgrade | 关闭新战斗请求，已有战斗短音约 30 毫秒淡出并回收。环境声用 0.35 秒降到原倍率的 25%，保留播放位置。UI 与音乐继续。恢复后不重播过去的战斗瞬态 |
| Victory / Defeat | 拒绝新战斗与选卡音，淡出所有音效和环境声。保留现有场景音乐行为 |
| Loading / 重开 / 卸载 / 返回大厅 | 停止旧会话音效，清空候选、冷却和顺序状态。加载失败不启动目标环境声。重试或重载同名场景按新会话注册 |
| 失焦与恢复 | 遵循主音量与后台静音设置，恢复焦点不补播。音效音量为零时不积压请求，恢复音量后环境循环可继续 |

在 [BattleStateMachine.TransitionTo](Assets/_Game/Scripts/Application/BattleStateMachine.cs) 更新 Current 后、启用菜单前同步状态，避免首张卡被错误拦截。不要全局暂停 `AudioListener`。结合 `BattleSession.OnDestroy`、活动场景变化和会话代号进行幂等清理。旧会话的销毁回调不能清掉新会话。编辑器关闭域重载时也要重置静态引用并解除事件订阅。

## 5. 开发顺序与交付

以下保留首版排期估算。按一名熟悉本项目的 Unity 开发估算，共 **5–7 人日**，包含首轮调音与回归。新素材制作、多平台专项优化和后续 66 组扩展另计。

| 阶段 | 人日 | 开发内容 | 通过条件 |
|---|---:|---|---|
| 1. 配置与最小可听版本 | 1–1.5 | 两表、目录生成与只读检查，常驻入口，Player 音源池，青鳍哨 1P / 3P | 靶场和开发包均能播放。切视角选对音色，改变音效音量不改变音乐 |
| 2. 分组与玩家动作 | 1 | 其余分组，暂停与清理，脚步、翻滚、Map01 循环 | 地面与空中、滚动与展开、暂停与切图都正确，重开无叠音 |
| 3. 敌人及高密度反馈 | 1–1.5 | 攻击、预警、爆炸、爆墨、拾取，3D 衰减、限流和抢占 | 单只自爆四拍正确，打断、回池与高密场景不会产生幽灵预警 |
| 4. 升级与界面 | 1 | 升级批次、出牌、选择、徽章、跳过与读档 | 连升、空位不足、跳过和暂停选卡均符合事件清单 |
| 5. 性能与听感验收 | 1–2 | 压测、录音、设置与存档回归、开发包验证、调表、归档 | 通过下列测试，提交参数、性能记录和已知限制，更新通用功能登记与 README |

阶段 1 的评审重点是两种视角的听感与设置联动。阶段 3 的重点是近处危险能否在连续射击中被分辨。阶段 4 重点听升级与三张卡是否互相遮盖。可通过音效调试窗口临时关闭某组。总开关只短路 Sfx 入口并清理已占用槽位，音乐与设置保持运行。

## 6. 验收清单

以下为验收目标。实际覆盖、性能数据及待人工试听的项目单独记录在[验收记录](AUDIO_SYSTEM.md)。调试版输出每条规则的请求、成功、合并、超距、静默、缺失、抢占与峰值并发。计数与实际调用音源分开，方便在无音频设备的批处理测试中验证业务事件。

| 编号 | 场景及操作 | 可判定的通过条件 |
|---|---|---|
| A01 | 目录检查及反例 | 15 个事件、17 条规则、37 条文件一一覆盖。交换卡牌次序、删除一个变体、设置非法音高、重复键、超过声部预算均被只读检查发现。反例使用内存副本 |
| A02 | 靶场单发、三连发、连射、换弹芯、换机架、视角贴墙 | 请求数等于有效青鳍哨 FireGroup 次数，三连发成功三次则三声。无额外弹丸重复，1P / 3P 不串池。连续成功抽样 100 次无相邻同变体 |
| A03 | Map01 平走、顶墙、跳跃、翻滚、暂停中途恢复 | 按有效着地节奏发声，空中和实际静止无脚步。一次成功翻滚各一声，冷却期间按键不响。五项留静无额外请求 |
| A04 | 单只自爆敌人，分别在 30、60、140 FPS、卡顿、受击、冻结、死亡和读档下运行 | 正常顺序 1→2→3→4→爆炸，触发相对阈值误差至多一逻辑帧。跨拍不堆播，提前击杀无后续预警和爆炸，复用后从第一拍开始 |
| A05 | 同帧 100 个露珠、50 个死亡爆墨请求，叠加 5 个不同距离的自爆预警 | 冷却为空且无升级时当帧拾取和爆墨各最多一声。预警独占测试保留最近 4 个来源。单组与整体上限始终满足，实际经验、击杀和掉落不变 |
| A06 | 三选一入场、详细说明切换、背包满、提前跳过、双击、连续升级、宝箱及 Boss 奖励 | 普通入场 3 个固定卡位各一次。成功选择只发 select 与 fly 各一次，跳过只发 exit 并取消未出牌。一次连升仅一次升级提示，每批新卡正常入场。宝箱和 Boss 面板不套用三选一 |
| A07 | 暂停、失焦、保存/取消设置、把主音量设 80%、音效设 50%、音乐设 0 | 在事件增益及其他倍率都为 1 的 2D 测试音上，音效线性输出倍率为 0.4，音乐静音。修改音效为 0 后恢复音乐验证互不影响。重启设置保留 |
| A08 | Map01→其他地图→大厅→靶场，含读档、重开、加载失败重试，循环 10 次 | 常驻服务仅 1 个，活跃监听器仅 1 个，Map01 循环最多 1 条且离场归零。旧会话无残音、无延迟补播、无新增常驻槽位。音乐和 Boss 切换正常 |
| A09 | 同种子、同输入分别开启和关闭音效，模拟目录不可用 | 对比弹药、击杀、掉落、经验、奖励选项和存档核心字段。结果相同，错误只记录一次，游戏可继续 |
| A10 | 开发包在同一设备、同一战斗负载下预热 10 秒后采集 60 秒，开关音效各 3 轮 | 预热后音效调度热路径托管分配目标 0 B/帧。短音并发 ≤24，环境 ≤1，音乐 ≤2。首版目标为主线程音效调度 P95 ≤0.3 毫秒，记录平台、首次加载、音频线程占用和内存，超标先定位再调整 |
| A11 | 耳机与外放分别试听开火、近处自爆、磁吸拾取、升级三选一和 60 秒环境循环 | 保留开火辨识度和四拍增强关系，能判断危险方位，卡牌提示分明，环境接缝无明显点击声。保存含音乐的混合录音检查削波与长时间听感 |

**现有回归入口**　运行 `Tools/Validation/Project Regression (Edit Mode)` 与 `StartMenuFlowCheck.RunSettings`。结合 [EnemyAttackPlayCheck](Assets/_Game/Scripts/Editor/EnemyAttackPlayCheck.cs)、[BattleItemChoiceBuilder](Assets/_Game/Scripts/Editor/BattleItemChoiceBuilder.cs)、[DewOrbPlayCheck](Assets/_Game/Scripts/Editor/DewOrbPlayCheck.cs)、[SaveSlotPlayCheck](Assets/_Game/Scripts/Editor/SaveSlotPlayCheck.cs) 和 [BattleFrameTrace](Assets/_Game/Scripts/Battle/BattleFrameTrace.cs) 加入针对性用例。计数测试验证时序和次数，打包实听验证资源收录、空间感、掩蔽和延迟。

**后续扩展**　先补其他武器与地图对应的资产，沿用机架键和地表映射。命中与受击素材评审通过后再增加独立事件。若目录预热和内存测量显示全量常驻成本过高，按公共音、武器和地图拆包。需要独立环境滑杆、动态压低音乐或总线效果时，再评估 AudioMixer。
