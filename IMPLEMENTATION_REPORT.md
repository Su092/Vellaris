# S 游戏工程重构实施记录

2026-12-14 · Unity 6000.6.4f1 · [评审基线](PROJECT_REVIEW_2026-12-14.md) · [通用功能登记](COMMON_FUNCTION_REGISTRY.md)

## 改表操作

1. 修改 [Balance](Assets/_Game/Resources/Balance) 下的 UTF-8 TSV。沿用既有表头、主键、枚举编号和列表顺序。数值用小数点，概率用 0 到 1，时间用秒。
2. 在编辑模式检查报错，再重新进入游戏预览。播放中导入不会把新配置插入当前局。正式局在初始化时把配置写入现有兼容字段，练习场保留场景覆盖。验证脚本仍可在开局后调整拾取和波次。
3. 退出播放后运行 `Tools/Balance/Validate & Build Balance Catalog`。构建器先在内存校验，再写入生成资产。发布时源表和生成资产一起提交或回滚，避免手改资产。
4. `Tools/Balance/Check Catalog (read only)` 按固定表顺序、文件名、结构版本和规范换行后的内容计算 SHA-256。实际打包前也会执行，资产过期或缺失会阻止构建。资产仍内嵌文本，启动时建索引。
5. `Tools/Validation/Balance and Flow Regression` 使用内存中的错误输入和改价样本做回归。完整编辑器检查为 `Tools/Validation/Project Regression (Edit Mode)`。其中历史一致性检查包含固定数值和旧 CSV 文案，主动调参时需独立评审其预期。

| 目标 | 数值来源 | 生效位置 |
|---|---|---|
| 拾取半径 | Player.pickupRadius | BattleSession.BindRules → FloatingBattlePickup |
| 普通生命掉落概率 | EconomyAndWorld.normalHeartChance | BattleSession.BindRules → RollHeartDrop |
| 商店间隔、开箱经验 | EconomyAndWorld.shopSpawnInterval、chestOpenXp | BattleWorldRewards.Bind → Tick |
| 地图时序、波次与范围 | SpawnRules 按 mapId 查找 | SpawnRules.Apply → RunDirector、EnemyRegistry 和 HUD |
| 刷新费用 | EconomyAndWorld.shopRefreshCost | ShopStock.RefreshCost → ShopView、ShopStock.Refresh |

**音效表**　2026-12-28 新增的 `SfxEvents.tsv` 和 `SfxBuses.tsv` 单独执行 `Tools/Audio/Validate & Build SFX Catalog`。随表提交 `Resources/Audio/SfxCatalog.asset` 及对应元数据。编辑模式项目回归和构建前均会检查目录。详见[音效维护与验收](AUDIO_SYSTEM.md)。

## 模块与兼容

- 新增 [S.Gameplay.Flow](Assets/_Game/Scripts/Application/Flow) 纯 C# 程序集，仅引用 Domain。RewardFlow 管理奖励选择、去重和待选衔接，ScreenTransition 描述状态变化。BattleSession 保留场景方法、替换操作和 Unity 对象装配。
- [BalanceDatabase](Assets/_Game/Scripts/Core/Domain/Balance/BalanceDatabase.cs) 分组映射，地图和模型记录返回稳定引用。新增单行、重复键、引用、区间、价格、布局容量等检查。当前界面按四个宝箱配件选项、最多两次选择、最多五个商店格校验。
- UI 购买、刷新、移动和丢弃经过会话。共用卡片绑定、槽位布局和等级标签。旧显示结构与序列化槽位类型保留。入口检查扫描 UI 的直接写入和加载场景调用，属于文本检查，不能替代人工评审。
- 同帧战斗按键使用 BattleInputSnapshot.Sample。保留移动轴、跳跃、冲刺和菜单自己的输入语义。批量 Box 查询统一扩容；出生占用检测仍以固定缓冲区满为占用。
- 资源键与部分行为列仍有校验或标识用途，新增资源与行为需同步更新 Unity 引用或实现。文案继续由 PartsText 提供，旧 CSV 作为对照。尚未自动推导所有文案数字。

## 性能实验

使用 Windows 诊断构建，1280 × 720，批处理 crowd 模式，排除预热帧。每轮约 63 个存活实体。表内均为毫秒，前三列为帧耗时分位数，最后一列为 EnemyAI 采样每帧均值。

| 轮次 | P50 | P95 | P99 | EnemyAI |
|---|---:|---:|---:|---:|
| 基线 1 | 0.5961 | 1.0895 | 1.6989 | 0.06469 |
| 基线 2 | 0.5829 | 1.0224 | 1.6091 | 0.06287 |
| 基线 3 | 0.5775 | 1.0345 | 1.6005 | 0.06234 |
| 候选 1 | 0.7343 | 1.7347 | 4.2489 | 0.08021 |
| 候选 2 | 0.9172 | 2.0370 | 4.6719 | 0.10149 |
| 候选 3 | 0.6382 | 1.2625 | 1.9081 | 0.06178 |
| 最终 1 | 0.5906 | 1.0934 | 1.6198 | 0.06344 |
| 最终 2 | 0.5544 | 0.9507 | 1.5339 | 0.05894 |
| 最终 3 | 0.5827 | 1.0307 | 1.5735 | 0.06211 |

候选版本长帧增多。采样跨越不同系统负载时段，期间 Windows 报告过分页文件不足，无法从该实验隔离单项改动的成本。已撤回跳过空状态更新的实验分支并重建。最终三轮 P95 中位数为 1.0307 ms，基线为 1.0345 ms，差异落在轮间波动范围内。分配计数为 -1，表示不可用。批处理数据不能代表实际玩家画面帧率，暂无稳定提速结论。

## 验证与边界

验证在隔离项目中进行。工作区原始快照和日志位于 `workspace/Temp/review_1797217963470/`，该临时目录不随 Git 提交。保留原有未提交修改和旧检查依赖的反射入口，未变更源表默认值、场景、预制体或材质。

| 检查 | 结果 |
|---|---|
| 文件核对 | 最终脚本与测试副本逐字节一致。相对工作区快照涉及 32 个 C# 文件。Assets 下脚本目录外的 1,409 个文件均与快照一致 |
| 编辑模式综合检查 | 通过。包含入口扫描、错误表、改价、重复领奖、多地图查询、12 表一致性、HUD、字体与资源导入 |
| 播放模式 | HUD、经验拾取、生命拾取、昼夜、构筑循环和开始菜单流程全部返回 0 且输出 PASS。最终调整后另复跑 HUD 和构筑循环 |
| Windows 诊断包 | 最终 Map01 构建成功，三轮 crowd 采样均正常退出。未打正式发行包 |

播放模式日志中出现 UnityEditor.Search.SearchDatabase.EnumerateAll 索引越界，改动前的菜单基线也出现该异常。游戏检查均完成，但编辑器日志并非零异常。未逐分辨率人工比对画面，未对所有场景采集 GPU、内存或冷启动数据。
