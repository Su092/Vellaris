# S 游戏工程 —— 项目全景总结文档（Project Summary）

> **文档性质**：现状全景梳理与技术基线盘点（不改动任何现有代码与资源）  
> **配套方案文档**：  
> - 代码结构、性能优化与渐进重构方案：[PROJECT_REFACTOR_PLAN.md](PROJECT_REFACTOR_PLAN.md)  
> - 通用功能唯一入口登记表：[COMMON_FUNCTION_REGISTRY.md](COMMON_FUNCTION_REGISTRY.md)  
> - TSV 配置表驱动体系设计：[TSV_SCHEMA_PLAN.md](TSV_SCHEMA_PLAN.md)

---

## 1. 项目定位与工程技术基线

本项目（代号 **S 游戏工程**，主角“青瓷”）是一款基于 Unity 开发的 **3D 第一/第三人称链式武器构筑生存射击游戏（FPS/TPS Roguelite Arena Shooter）**。核心特色是将“乐器/瓷器化武器”与“槽位顺序敏感的链式配件编程构筑”融合在 8 分钟高密度竞技场生存闭环中，并配以鲜明的暖杏日景 / 深紫夜景水墨瓷釉风格化视觉表现。

| 维度 | 当前工程现状 |
| :--- | :--- |
| **引擎与渲染** | Unity `6000.6.4f1`（Built-in 内置渲染管线，Windows 默认 D3D11，`1920×1080`） |
| **核心依赖包** | `com.unity.ugui` (`2.6.0`)、`physics`、`animation`、`particlesystem`、`imageconversion`、`imgui` |
| **代码规模** | 共 **106 个 C# 脚本**（约 17.5k 行），暂未划分 `.asmdef`（全部位于默认 `Assembly-CSharp` / `Assembly-CSharp-Editor`） |
| **脚本目录分布** | `Core`（6 个纯规则类）、`Battle`（34 个战斗与弹药表现类）、`Player`（1 个移动控制类）、`UI`（34 个界面与动效类）、`World`（12 个环境与泼墨类）、`Editor`（19 个构建器与自动化验收诊断脚本） |
| **在库场景（4 个）** | `Arena_Scene_StartMenu.unity`（主菜单）、`StartRoom_Scene_Interior.unity`（开始房间）、`Arena_Scene_Map01.unity`（主战场）、`Arena_Scene_WalkTest.unity`（靶场行走测试） |
| **现有配置资产** | `Assets/_Game/Resources/配件文案清单.csv`（39 项可用配件标签与三级描述模板）、`Assets/_Game/Resources/BattleRounds/*.asset`（弹种网格与表现配置） |
| **仓库与文档差异校准** | 1. `EditorBuildSettings.asset` 中仍登记有处于禁用状态的 `Arena_Scene_Day.unity` 与 `Arena_Scene_Night.unity`，但仓库 `Assets/_Game/Res/Scene/Arena/` 下无此二文件（由 `OutdoorLandscapeBuilder` 按需烘焙预览）；<br>2. `README.md` 引用的 `workspace/`（Blender 源文件、设计参考表、外部批处理脚本）不在当前 Git 工作树内，重构前需完成一次文档与实际入库清单校准。 |

---

## 2. 场景流转与核心玩法闭环

```text
[Arena_Scene_StartMenu] ──(开始游戏 / 选择7套满级流派体验 TrialLoadout)──► [StartRoom_Scene_Interior]
   ├─ 90s 自动昼夜循环与追逐背景演绎 (StartMenuDayNightCycle / StartMenuChase)     ├─ 承接主菜单昼夜相位，室内外同步调色
   ├─ 画面设置面板 (帧率上限 / 窗口模式 / 分辨率持久化 MenuDisplaySettings)        ├─ 水晶球交互 (F)：双环停靠动画 + 局外养成页 (OrbGrowthPage)
   └─ 流派体验弹窗 (TrialMenu：携带 StartingLoadout 预设进入后续流程)             └─ 瓷白浮空传送门 (F)：异步加载进入主战场 Map01
                                                                                          │
                                                                                          ▼
[Arena_Scene_WalkTest] (开发验收靶场)                                        [Arena_Scene_Map01] (8分钟生存构筑主战场)
   ├─ practiceRange = true，暂停常规波次刷怪                                    ├─ 0~480s 线性威胁增长 + 普通怪波次 (上限 14→72)
   ├─ 前方 8m 生成 3 只无敌练习靶，开局背包塞满全 39 种 1 级配件                   ├─ 240s / 330s / 420s 精英入场 (切3s夜景，击杀掉折函宝箱)
   └─ 按 B 随时开关升级台测试任意槽位联动、击退、牵引与特效                        ├─ 动态投放共鸣音叉升级台 (装配/合成) 与 150s 水源商店
                                                                                └─ 480s 重甲 Boss 入场 ──► 击败胜利 / 生命归零失败 ──► 结算页返回开始房间
```

### 2.1 角色移动、视角与持枪表现（`LandscapeWalkTest` + `BattlePlayerView`）
- **运动参数**：初始生命 `100`，常态移速 `3.0 m/s`，左 Shift 冲刺 `4.35 m/s`（持续 `0.55s`，冷却 `1.4s`），跳跃高度 `1.3 m`（重力 `22`），受击无敌保护 `0.25s`，活动区由 `LandscapePlayArea` 限制在默认半径 `104 m` 的圆形场地内。
- **第一 / 第三人称平滑切换**：按 `V` 在第一人称手部网格（`Battle_Model_QingciHands`）与右肩第三人称全身模型（`Battle_Model_Qingci`）间以 `0.36s` 过渡；第三人称悬臂带近裁剪面球形防穿墙检测与 `7°` 转向柔和滞后，动作采用 `PlayableGraph` 手动混合待机与跑步姿态。

---

## 3. 武器、链式槽位编译器与 39+1 配件体系

### 3.1 双武器持有与六把青瓷乐器枪械
玩家单局最多同时持有 **2 把武器**（`GunLimit = 2`，战斗中按 `Q` 快切；第二把及后续替换通过**精英折函宝箱**的武器奖励卡获取，替换时 `RunState.TransferRack` 自动压缩旧枪配件并保底保留至少一枚弹芯，溢出配件自动移入背包）。

| 武器中文名 | 原生核心 ID | 资源标识 | 槽位数 | 基础伤害 | 弹匣容量 | 换弹时间 | 基础射速 | 原生弹种形态 |
| :--- | :--- | :--- | :---: | :---: | :---: | :---: | :---: | :--- |
| **三孔笛枪**（默认开局） | `DewCore` | `ThreeHoleFlute` | **12** | 18 | 50 | 1.50s | 6.0 /s | 水滴直线弹，命中液滴飞溅与表面留痕 |
| **青籽短铳** | `GrenadeCore` | `SeedPistol` | **8** | 31 | 40 | 2.40s | 2.0 /s | `1.35×` 重力抛物线大水珠榴弹，碰墙/怪弹跳，落地 `5.5m` 范围爆炸 |
| **双叉音枪** | `FocusCore` | `TuningFork` | **10** | 14 | 48 | 1.20s | 8.0 /s | 视口 `17.5%×26%` 自动索敌聚焦光束，聚焦满 8 层爆发，目标死亡时剩余层数转给最近的存活敌人，合并上限 7 层 |
| **花冠喇叭枪** | `HornCore` | `FlowerHorn` | **11** | 24 | 44 | 1.90s | 2.5 /s | `21×21` 遮挡掩码扩散三圈声波，穿透并最多扫过 5 名敌人 |
| **荚铃** | `SeedCore` | `SeedPod` | **8** | 10 | 60 | 1.65s | 9.0 /s | 五孔轮射高速荚籽弹（`92 m/s`），播放 `60%` 缩放水滴泼溅 |
| **垂舌铃**（当前停用） | *(原索引 15)* | `ClapperBell` | — | — | — | — | — | `90°` 向前扩张扇形声波，命中施加 `50%` 减速 `2s`（代码保留 `Bell` 分支） |

### 3.2 九种可装配弹芯（5 种原生弹芯 + 4 种特殊机制弹芯）
子弹与辅助配件**共用枪槽**，开火游标 `cursor` 按槽位顺序循环读取未被跳过的弹芯槽：
- **5 种原生弹芯**：`DewCore`（露珠芯，`100%/150%/200%`，耗弹 1）、`GrenadeCore`（水冠芯，`85%/127.5%/170%`，耗弹 3）、`FocusCore`（聚焦芯，`30%/40%/50%`，满 8 层额外 `300%/350%/400%`，耗弹 1）、`HornCore`（涟音芯，`70%/105%/140%`，寿命 `2.4/2.7/3.0s`，耗弹 2）、`SeedCore`（荚籽芯，`80%/100%/120%`，耗弹 1）。
- **4 种特殊弹芯**：
  - `Gravity`（**引力弹**，史诗级特殊弹，耗弹 6）：命中生成半径 `3m×Area` 的黑洞，持续 `3/3.5/4.5s`，牵引敌人并每秒造成跳伤；若配合 `KillRelay`（狩）+ `Burst`（积能）击杀敌人，触发专属奇观 **`GravityRain`（四重星落）** 在目标四周环形依次天降引力弹。
  - `Magnet`（**磁力弹**，耗弹 1）：正负极交替发射，敌人标记存续 `4/5/6s`（地形减半）；**同一敌人**集齐正负极化合为头顶共鸣闪电球持续落雷，**6m 内不同位置**异极连成 13 节点动态噪声磁力电线切割沿途敌人。
  - `ChargeLaser`（**蓄力激光**，耗弹 1/0.1s）：点按（`≤0.1s`）固定射出 5 段（耗 5 弹），长按至 `2.0s` 满蓄射出 35 段（耗 35 弹）并提升单段倍率至 `8%/9%/10%`，穿透直线墙前全部敌人。
  - `Palu`（**帕鲁弹**，耗弹 5）：抛物线落地破壳召唤翠鸟伙伴（同场最多 3 只，超出自动淘汰最早一只），存活 `6/10/15s`，每 `0.75s` 自主索敌发射继承母弹散射数（`SummonPellets`）与词条的露珠弹。

### 3.3 `GunRuntime.Refresh` 四阶段链式槽位编译管线
项目最具深度的核心规则在于 `GunRuntime` 对装备槽数组 `Equipment[0..ActiveSlots-1]` 的四阶段编译：
1. **阶段一：从左向右展开复制（`Echo` 留声）**：若槽位 `i` 为 `Echo`，自动克隆左侧最近非空槽位 `previous` 的配件种类，但强制使用 `Echo` 自身的等级（Ⅰ/Ⅱ/Ⅲ），并记录 `copySources[i]` 供 UI 悬停高亮。
2. **阶段二：从右向左逆序构建弹芯与接力链（`Build` + `ImpactRelay` / `KillRelay`）**：
   - 之所以**从右向左逆序**构建，是为了让右侧子弹先完成自身下游接力链封装，左侧子弹通过 `ImpactRelay`（谢幕礼：命中必射右弹，伤害 `85%/100%/115%`）或 `KillRelay`（狩：跳过右弹常规轮射 `Skip = true`，左弹击杀时 `60%/70%/80%` 概率触发右弹）捕获右弹时，能够天然支持**多级链式递归触发**。
3. **阶段三：多作用域修饰符叠加与互斥裁决**：
   - **全枪武器属性**：`Magazine`（扩容 `+20/30/40%`）、`QuickReload`（速效 `+10/20/30%`）、`FireRate`（射速 `+15/30/45%`）。
   - **全枪弹芯增益**：`Amplifier`（威能）、`Accelerator`（急速）、`Caliber`（极巨化）、`Pierce`（穿透 `+1/2/3`）、`Freeze`（寒冰）、`Overload`（超载）、`Concentration`（集束）、`Duration`（长效）、`Lifetime`（持久）；弹道改写 `Homing`（追踪）/ `Guidance`（引导）/ `Orbit`（回环）按**最左首个生效**；`ReturnShot`（回旋）按**最右覆盖生效**。
   - **右侧单弹修饰（`Bullet(i, +1) == index`）**：`Scatter`（散射 3 发，首个生效）、`Lightning`（跳电）、`Blast`（爆炸）、`Burn`（余烬）、`Plague`（毒孢子）、`Economy`（开源）；`Charge`（蓄力）、`Burst`（积能 `2/3/4` 连发且耗弹翻倍）、`Throttle`（节流：耗弹锁死为 1，伤害缩放 `50/60/70%`）均按同类**最右覆盖生效**，且 **`Charge` 生效时自动取消该弹的 `Burst` 连发**。
   - **左右双邻修饰**：`Area`（广域 `+30/60/90%`）同时放大自身左侧最近一弹与右侧最近一弹的范围。
4. **阶段四：从左向右解析双弹配对（`TwinCast` / `Alternation`）**：
   - 锁定右侧连续两枚未跳过弹芯 `a` 与 `b`，将 `b` 标记为 `Skip = true`：
   - `TwinCast`（双色排簧）：开火时同时射出 `a` 与 `b`，仅按 `a` 的基础消耗乘 `1.50/1.35/1.20` 计费；
   - `Alternation`（轮奏）：每次开火在 `a`、`b` 形态间交替切换，每次造成 `(DamageA + DamageB) × 80%/90%/110%` 的合算高伤。

### 3.4 背包、合成与安全保护（`RunState` + `ItemFusion` + `UpgradeStationView`）
- **槽位布局**：总索引 `0..26`，其中 `0..11` 为枪槽区（按当前武器 `Slots` 激活前 `8~12` 格，其余槽锁定），`12..26` 为 `15` 格背包区。
- **三级合成**：两个同种类、同等级（`< 3` 级）的配件在枪槽或背包间拖拽重叠，直接在目标格合成为 `Level + 1`（最高 Ⅲ 级）。
- **最后一枚子弹保护**：任何移动、交换或合成操作若导致当前激活枪槽内没有任何弹芯（`IsBullet`），操作会被原子回滚，确保玩家永远不会陷入“空枪无法射击”死锁；背包内配件拖至右下丢弃框悬停满 `1.5s` 可销毁腾出空间。

---

## 4. 敌人 AI、波次导演、局内经济与环境渲染体系

### 4.1 威胁曲线与敌人集群分离（`RunDirector` + `BattleEnemy` + `BattleCrowd`）
- **波次时间线**按地图读取 `SpawnRules.tsv`。Map01 与 Map03 在 480 秒进入关底，击杀 3 只精英可提前触发。Map02 与 Map04 在 360 秒进入关底。普通怪单波 2–7 只，存活上限 14–72 只，间隔从 2.4 秒降至 1 秒。威胁度从 0 增至 1，新敌人生命乘 `(1 + 0.8 × Pressure)`，伤害乘 `(1 + 0.4 × Pressure)`。试炼模式生命额外翻倍，波次密度直接满压，精英间隔减半。
- **敌人分级与攻击**按模型原尺寸入场。普通波次共用二级和三级的 8 种模型，按 `Enemies.tsv` 权重抽取。精英阶段抽取 `HookneckCrest` 和 `HookcapTwin`，关底生成唯一的 `HornGuard` 并停刷精英。两只远程怪 `FinwheelSoft` 和 `FinwheelFins` 整体内缩后各发射一枚黑墨弹，分别后退 0.55 米和 0.65 米。自爆怪 `BoulderSoft` 在 2.1 米内蓄势，对 3.2 米内无遮挡的玩家造成高伤。
- **角色共用步态**由 `QingciLocomotion` 和 `QingciElasticMotion` 计算。每只敌人用独立的无网格参考骨架，`EnemyCharacterPose` 读取重心、脚步与末端惯性，`EnemyMotion` 将动作映射到敌人骨架。`Foldwing` 的悬停高度随振翅与俯冲变化。
- **密集敌群平面分离与动画降频**：`BattleCrowd` 在 `FixedUpdate`（顺序 `50`）中对所有存活敌人的有向包围盒（OBB）执行最多 6 趟扫掠分离，防止怪海重叠穿模；`BattleEnemy` 依据实际相机距离与画面占比调整采样频率。近景和大轮廓逐帧更新，其他可见敌人移动时按 60 或 30 帧每秒采样，画面外按 8 帧每秒采样。攻击判定帧强制采样。统一用 `MaterialPropertyBlock` 驱动受击闪白（`_HitFlash`）与四种异常着色（`_StatusInk`：灼烧/疫病/霜冻层数/冰封）。

### 4.2 局内三维经济与世界交互点（`BattleWorldRewards` + `ShopStock`）
1. **经验与升级三选一**：升至下一级需 `2L² + 5L + 8` 经验（上限 `20` 级）；普通怪 `8 XP`、精英 `48 XP`、Boss `80 XP`、开精英宝箱 `120 XP`。连升多级时通过 `Pending` 队列逐次弹出带入场/悬浮/弹簧拉伸动效的三选一卡片（`BattleItemChoiceView`）。
2. **心形软糖治疗**：敌人死亡爆裂动画播放至 `80%` 时同步生成露珠经验球与软糖（普通怪 `0.5%` 独立掉率，精英 `100%` 必掉）；玩家不满血时靠近自动吸取恢复 `50%` 最大生命，满血时保留在原地供后续救急。
3. **精英折函宝箱（`EliteChestView`）**：精英击杀原地掉落折函宝箱，按 `F` 播放开箱动画后获 `120 XP` + `15` 水源，展示 **4 张稀有度升一档的配件卡（史诗封顶，弹芯保类）+ 1 张未拥有武器卡**，常规允许 **5 选 2**（背包仅剩 1 格且无法装枪时降为 5 选 1）。
4. **共鸣音叉升级台**：首台在 `20~25s` 投放，后续每 `6.4~9.6s` 按 Weibull 分布 `1 - exp(-(t/67.2)^5)` 检定（`86.4s` 检定必出，最晚 `96s` 保底落地），小地图外带距离衰减白光柱指引（`StationGuide`），使用一次关闭界面时释放击退冲击波（`StationShockwave`）。
5. **水源货币与水源商店（`ShopView`）**：击杀普通怪掉 `1`（70%）或 `2`（30%）水源、精英 `10`、Boss `25`、开箱 `15`。每 `150s` 在战场空地投放一座浮石水源商店（5 个商品位，定价：普通 `18` / 精良 `27` / 弹芯 `36` / 稀有 `42` / 史诗 `63`，刷新费 `8` 水源，售罄自动退场）。
6. **商店随机三合一**：从背包选 3 件同等级、同大类的物品，种类和稀有度不限。满级和首领融合成品不可选。成功从本局未屏蔽的同类奖励池按稀有度加权抽取 1 件高一级物品，放入首个选中格。失败消耗全部材料，按三件商店标价总和的 50% 返还水源点，向下取整。同一局内各商店、两类材料共用次数，成功率依次为 100%、70%、35%、17.5% 并继续减半，失败也计次。

### 局外养成、首领融合与等价交换

- 在开始房间靠近水晶球按 F。局外选择自动存到本机 `S.Preparation.v1`，开始新局时生效。练习场保持全配件，不触发养成、解锁和合约。
- 屏蔽覆盖初始弹芯、流派体验预设、新获得武器的弹芯、升级、宝箱、首领和商店。至少保留 5 种配件和 1 种弹芯。预设移除被屏蔽的配件，若没有弹芯，优先补入未屏蔽的原生弹芯，否则使用可用列表中的第一种弹芯。
- 魔法物品须携带 1～2 件。潮汐钱袋初始携带，精英宝箱额外给 20 水源。常青芽在单局击败 60 个敌人时解锁，每 20 次击败恢复 8% 生命上限。星露棱镜在击败精英后解锁，拾取经验增加 25%。守夜铃在击败首领后解锁，每图抵挡第一次伤害。
- 每击败一个地图首领获得一次融合，次数跨图累计，新局重置。仅提供逻辑入口 `BattleSession.TryFuseParts(primary, donor)`，参数沿用背包移动的槽位编号。主件保留种类和等级，副件消耗。连续数值继承一半增减量，弹芯继承部分基础伤害，复制、配对和接力等机制转为伤害加成。成品不可再融合或同类升阶。失败不消耗次数或物品。
- 第 2～4 图各有 40% 概率弹出等价交换，四份合约随机展示三份，可按 Esc 跳过。薄冰提高受到的伤害，枯泉禁止治疗，献纳暂停击败收益，追猎缩短受伤保护。完成目标立即解除限制，恢复全部生命并获得 100～150 水源。未完成的合约在离开本图时失效。
- 回归入口为 `PreparationCheck.Run`、`MapProgressionCheck.Run`、`StartMenuFlowCheck.Run`。批处理使用隔离的内存档案。

### 4.3 风格化环境渲染与视觉特效亮点
- **日夜与青绿麦地双通道调色（`LandscapeDayNight`）**：精英或 Boss 在场时以 `3.0s` 平滑切入深紫夜景，清场或击败 Boss 后切回暖杏日景（预留 `SetGreen` 青绿麦地权重），同步驱动地面、天空盒、近深远浅双色阶树石障碍物材质及全局 Shader 参数（`_ArenaNightBlend` / `_ArenaGreenBlend`）。
- **GPU Instancing 视锥分块草场（`LandscapeGrassField`）**：按固定种子在 `104m` 活动区及外延 `16m` 渐变边缘生成草簇矩阵，划分为 `12m × 12m` 空间分块、每批最多 `511` 株，在 `Camera.onPreCull` 中做视锥平面 AABB 剔除后调用 `Graphics.RenderMeshInstanced` 无阴影提交，并共享树石轮廓投影缓存（`LandscapeShadowLight`）。
- **精英屏幕剪影内缘描边（`EliteContours`）**：挂载于主相机 `CameraEvent.BeforeForwardAlpha` 的 `CommandBuffer`，仅在视锥内存在存活精英时申请 `RFloat` 临时 RT 写入精英个体 ID，第二遍 Pass 仅沿整只精英外轮廓内侧采样绘制珊瑚红细线，肢体自重叠处无杂线且受场景墙体正确遮挡。
- **动态网格附着泼墨（`EnemyInkSplash`）**：敌人爆裂消隐瞬间生成 1 主斑 + 10~15 颗抛物线卫星墨滴，单次合并至一个 `MarkDynamic` 网格（`34` 顶点/滴，共享静态拓扑缓存），以 `30 Hz` 形变展开；若墨滴在飞行途中击中树木/岩石表面（`PrepareScenery` 预建 `Layer 10` 碰撞代理），会自动绑定接收物局部矩阵贴合表面并在 `2.4s` 停留后平滑淡出，开局通过离屏 `32×32` RT 预热消除首杀 Shader 编译卡顿。

---

## 5. UI 界面矩阵与编辑器诊断工具链

### 5.1 运行时 UI 组件职责矩阵

| 页面 / 组件 | 核心脚本 | 主要功能职责 |
| :--- | :--- | :--- |
| **战斗主 HUD** | `BattleHudView`、`BattleHudBar`、`BattleHitMarker`、`BattleHudHealthFeedback`、`BattleDamageVignette` | 生命条受击残影与屏幕红晕、经验等级条、Boss 血条入场动效、倒计时、右上水源计数、换弹进度条与满弹闪光、随 `LastFiredSlot` 翻页的 3 格槽位指示、四斜标交替命中/击杀准星反馈、`32m` 圆形小地图标记池 |
| **升级与宝箱选卡** | `BattleItemChoiceView`、`EliteChestView`、`ChoiceCardUnit` | 升级三选一卡片队列、入场错峰翻转与正弦悬浮、弹簧挤压反馈、宝箱 5 选 2 多选高亮框与满枪替换确认视图 |
| **升级台与背包** | `UpgradeStationView`、`PartSlotTarget`、`PartDetailView`、`StationPartMotion`、`StationWeaponPreview` | 双武器预览切换、`8~12` 枪槽 + `15` 背包格拖拽/点击快移、合成飞行轨迹动效、满槽抖动拒绝边框、`1.5s` 长按丢弃进度框、悬停配件关联槽位高亮 |
| **水源商店** | `ShopView` | 浮石 5 槽商品展示、水源余额校验购买、8 水源刷新未售槽位、背包随机三合一 |
| **暂停与结算页** | `BattlePauseView`、`BattleSettlementView`、`MenuSettingsPanel` | 战斗中查看当前属性/装备与画面设置、放弃对局；胜败渐暗提示与按武器核心归集的全渠道伤害占比条形图展示 |
| **主菜单与房间 UI** | `StartMenuPlay`、`TrialMenu`、`StartRoomHud`、`OrbGrowthPage`、`SceneLoadingView`、`MenuNavigation` | 开始菜单、7 套流派体验分页选择、房间按键提示、水晶球魔法物品携带和配件屏蔽、异步场景过渡遮罩及键盘/手柄焦点波纹导航 |

### 5.2 编辑器构建器与帧级性能诊断工具（`Scripts/Editor/` + `BattleFrameTrace`）
- **帧耗时与 GC 采样器（`BattleFrameTrace` + `BattleFrameSimulation` + `BattleFrameDiagnostics`）**：支持录制最高 `65,536` 帧，逐帧采集 Windows QPC 时间戳、主线程托管内存分配字节数、Gen0 GC 次数、`FrameTimingManager` CPU/渲染线程/GPU 耗时，以及 **20 个细粒度任务区间**（`Spawn`、`Shot`、`Hit`、`Death`、`InkBuild`、`InkDeform`、`EnemyAI`、`MoveEnemy`、`LivePose`、`ProjectileStep`、`GrassSubmit`、`HudGUI` 等），导出 `frames.csv` 与 `engine.csv`，并内置 `noInk` / `noXP` / `noDeathFx` / `noFragments` / `crowd` 等多组消融实验模式。
- **专项自动化校验与场景构建器（19 个 Editor 脚本）**：涵盖室外地形树石烘焙（`OutdoorLandscapeBuilder`）、特殊弹药网格导入与贴图检查（`BattleSpecialAmmoImporter` / `ImportCheck` / `TextureImport`）、UI 预制体构建（`BattleItemChoiceBuilder` / `BattlePauseBuilder` / `UpgradeStationBuilder`）以及 HUD、字体、心形软糖、露珠、精英宝箱、切枪、主菜单流转等自动化 PlayMode 检查脚本。

---

## 6. 现状核心优势与待改进痛点小结

### 6.1 已有工程亮点（重构必须完整保留）
1. **核心构筑玩法闭环高度成熟**：`GunRuntime` 的四阶段链式槽位解析、双武器切换、精英宝箱升档与 7 套流派预设设计精巧，已具备极强的可玩性与组合深度。
2. **自带高规格性能可观测性基建**：`BattleFrameTrace` 与 `BattleFrameSimulation` 已埋入关键路径，可直接作为重构前后的定量性能基准仪。
3. **风格化渲染克制且高效**：草场 GPU Instancing、离屏泼墨预热、按距离/可见性分级骨骼采样、`MaterialPropertyBlock` 零材质实例化均体现了良好的底层素养。

### 6.2 制约后续扩展与性能上限的四大核心痛点（详见重构方案）
1. **超级类职责过载与跨层耦合**：`BattleSession`（约 940 行）、`BattleItemChoiceView`（约 670 行）、`SpecialAmmo`（约 590 行）、`BattleEnemy`（约 520 行）同时揉合了状态规则、输入采样、物理碰撞、对象生成、协程时序与 UI 刷新；纯规则类仍被引擎层直接包裹，缺少 `.asmdef` 边界。
2. **配置数据分散在 10+ 处硬编码**：玩家属性、枪械三维、9 种弹芯倍率、30+ 辅助配件三级数值、异常状态参数、敌人面板、波次曲线、掉落概率、商店定价、升级台 Weibull 参数全部写死在 C# `switch` 与常量中，且 `InstrumentRound` ScriptableObject 与 `GunRuntime` 存在冗余数值字段。
3. **通用能力多套并存（重复造轮子）**：命中伤害结算存在 4 条路径；对象池与裸 `new GameObject` / `Destroy` 混用；UI 按钮弹性缩放与槽位排布在多页各自手写；部分 UI 甚至直接改写 `RunState.Bag[]` 数组。
4. **后期高密战斗存在明确 GC 与 CPU 热点**：穿透弹/激光/爆炸/磁力线高频调用分配型 `SphereCastAll` / `RaycastAll` / `OverlapSphere` / `OverlapCapsule`；非持续聚焦束、黑洞粒子、死亡泼墨 Mesh、喇叭声波 `Texture2D` 每次创建销毁；`BattleCrowd` 每物理帧最多 6 趟全量排序；靠近交互点时 `BattleMenus.OnGUI` 仍触发传统 IMGUI 布局开销。
