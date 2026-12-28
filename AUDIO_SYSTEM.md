# 音效管理与首版验收

2026-12-28 · Unity 6000.6.4f1 · [开发方案与事件时序](AUDIO_SYSTEM_PLAN.md) · [资产登记表](AUDIO_ASSET_REGISTRY.md)

## 本机试听与试玩

本次 Windows 体验包位于 `Builds/FourMaps-Windows-x64-SFX-20261228/`。打开 `Listen.html` 可分段试听，需与 `SFX-Map01-60s.wav` 放在一起。双击 `FourMaps/Balabababa.exe` 从主菜单试玩。体验包使用独立的产品名 `BalabababaSfxTest_20261228`，存档与设置和常规版本分开。构建和测试记录保留在本机，Git 不跟踪 `Builds` 与 `workspace` 下的文件。

| 录音位置 | 关注点 |
|---|---|
| 0、4、8 秒 | 第一人称、第三人称、脚步和翻滚 |
| 14、17、20、23 秒 | 左、右、左、右四次预警及爆炸 |
| 26、36 秒 | 密集战斗与连续拾取 |
| 38、42、44、47 秒 | 升级及选卡、提前跳过、暂停和恢复 |

## 试听和调整

1. 在 Unity 菜单打开 `Tools/Audio/SFX Monitor`。点击编号试听原始 WAV，悬停查看文件名。原始试听不经过游戏混音。若当前编辑器没有试听接口，点击编号会定位资源。
2. 在靶场选择青鳍哨，用默认键 V 切换第一和第三人称，用鼠标右键切换攻击模式。两种视角各有四条变体。其他机架暂时没有发射音，换弹芯仍按当前机架发声。
3. 在 Map01 验证草甸循环、行走、翻滚、敌人预警、拾取及普通升级选卡。暂停时战斗音淡出，环境声降到四分之一。返回大厅后环境循环停止。地图音乐、首领音乐继续走现有音乐通道。
4. 播放时调试窗口按事件显示请求、启动、合并、超距、静默、缺失、拒绝、被抢占和峰值。可临时关闭全部音效或单个分组，退出播放后还原。玩家音量在游戏设置中保存。调试窗口的启动数表示调用了音源，听感还受距离、音量、设备和同时播放的声音影响。

| 修改内容 | 维护位置 |
|---|---|
| 音量、变体、音高、距离、冷却、并发、四拍时间 | [SfxEvents.tsv](Assets/_Game/Resources/Balance/SfxEvents.tsv) |
| 各组容量、游玩及弹窗音量、淡化时长 | [SfxBuses.tsv](Assets/_Game/Resources/Balance/SfxBuses.tsv) |
| 声音源文件 | [Res/Audio](Assets/_Game/Res/Audio) 中的 37 条 WAV，保留原路径、导入设置和 GUID |
| Unity 生成资产 | [SfxCatalog.asset](Assets/_Game/Resources/Audio/SfxCatalog.asset)，通过菜单生成，请勿手改 |

退出播放后运行 `Tools/Audio/Validate & Build SFX Catalog`，再运行 `Tools/Audio/Check SFX Catalog`。修改源表、WAV 或导入元数据都要重建。提交时带上表格、生成资产及相应的 `.meta`。项目编辑模式回归和构建前都会只读核对，缺失或过期会拦截构建。运行中的单个空引用只跳过对应请求。

新增事件时，在 [SfxId](Assets/_Game/Scripts/Infrastructure/Audio/SfxCatalog.cs) 末尾加枚举，更新 [SfxCatalogBuilder.Contract](Assets/_Game/Scripts/Editor/Audio/SfxCatalogBuilder.cs) 的事件名、选择条件、分组、文件名和数量，补表和对应的覆盖测试。首版检查固定为 15 组事件、17 条规则、37 条 WAV。新增武器时同步扩展 [Sfx.Fire](Assets/_Game/Scripts/Infrastructure/Audio/Sfx.cs) 的机架与视角映射。

## 运行规则

- [BattleSession](Assets/_Game/Scripts/Battle/BattleSession.cs) 持有本局 `Sounds`。在战斗初始化时预热目录，确认场景接收成功才开始播放。旧会话回调、转场失败和存档恢复不会补播旧动作。音效状态不写入存档。
- 业务侧在动作成立时调用 `game.Sounds.Play` 或 `PlayAt`。预警由攻击进度驱动，卡牌由 UI 动画驱动。变体与音高使用独立随机数。
- [SfxRuntime](Assets/_Game/Scripts/Infrastructure/Audio/SfxRuntime.cs) 负责距离、状态、冷却和同帧合并。[SfxVoicePool](Assets/_Game/Scripts/Infrastructure/Audio/SfxVoicePool.cs) 预建 Player 5、World 9、Danger 4、UI 6、Ambience 1 个音源。为音乐保留 2 个声部，另留 5 个余量。
- 玩家、界面、环境为 2D。敌人按音源到监听器的距离线性衰减。普通敌人同帧同类取最近位置。预警按敌人、复用代数和攻击轮次取消，危险组优先保留近处来源。同帧同拍预警和相同爆炸均分增益，各自保留空间位置。
- 场景音源默认归为音效。新增音源也要挂载 `SettingsAudioChannel`，音乐勾选 Music。该组件分别应用音效和音乐音量，主音量及失焦静音由 `AudioListener` 处理。五项留静动作和六组暂缓事件见[登记表](AUDIO_ASSET_REGISTRY.md)。

## 回归与复现

- 编辑模式运行 `Tools/Validation/SFX Catalog Regression` 检查完整映射及八个错误输入，并运行 `Tools/Validation/Project Regression (Edit Mode)`。
- 播放模式批处理入口为 `-batchmode -executeMethod S.EditorTools.Audio.SfxPlayCheck.Run -sfxLong`，不加 `-quit`。在单独工程副本运行，避免干扰工作中的 Unity。去掉 `-sfxLong` 只跑一轮切换。检查空引用时会有一条预期的 CardSelect 警告。
- Windows 压测可用 `Tools/Battle Diagnostics/Build CPU profiler player (Windows)` 生成从 Map01 启动的诊断包。运行 `BattleFrame.exe -batchmode -force-d3d11 -screen-fullscreen 0 -screen-width 960 -screen-height 540 -sfxBenchmark <输出目录>`。静音对照另换目录并加 `-sfxOff`。请勿与 `-battleTrace` 同用。正式包不含这个压力测试入口。
- 在 `frames.csv` 中只取 `cycle=0` 的 3,600 行，对 `Audio_ms` 求 P95。查看 `run.txt` 的计数器校准结果和 `sfx.txt` 的分组峰值、素材内存及输出峰值。字节计数不可用时，仅在已校准的 GC.Alloc 记录器没有事件的帧记 0 B，无法确定的值写 −1。

## 2026-12-28 验收记录

测试在独立工程副本中进行。主工程的脚本、配置和生成资产与测试副本逐一核对。未修改音乐文件、WAV、玩家存档格式及主工程设置。

| 方案编号 | 实测覆盖 |
|---|---|
| A01 | 15 组、17 条规则、37 个 WAV 引用与原 GUID 匹配。错序、缺变体、音高、预警拍点、重复键、超额声部、非法增益和距离反例均被拒绝 |
| A02–A03 | 两种视角、单发、三连发、全自动、换弹芯、换机架、装填、连续抽样 100 次、行走静止、腾空、翻滚两阶段和暂停恢复 |
| A04–A05 | 30、60、140 Hz 四拍顺序和时刻，卡顿、受击、冻结、早死、复用与读档。100 个露珠和 50 个爆墨同帧各启动一次，5 个预警保留最近 4 个 |
| A06–A07 | 提前跳过、双击、背包已满、连升、徽章飞入、宝箱、首领奖励和读档。主音量 80% 与音效 50% 组合倍率为 0.4，验证后台静音与独立音乐控制 |
| A08–A09 | Map01 → Map02 → 大厅 → 靶场 → Map01 共 10 轮。验证同图重开、失败重试、胜利清理、首领切曲和同种子下开关音效、空服务时的弹药、掉落、经验与奖励一致性 |
| A10 | 下表为 Windows 开发包的 6 轮测量。单独的编辑器检查在预热后执行了 600 次请求，未记录到托管分配 |
| A11 | 已测输出峰值、素材接缝与预警强度。耳机、外放的空间感、近身掩蔽及长时间听感待人工复听 |

**性能条件**　Windows x64，i7-13620H，RTX 5050 Laptop，Direct3D 11，Ultra，960 × 540，60 FPS。以 Map01 为载体，固定位置和请求序列，预热 10 秒后采样 60 秒。关闭组仍加载目录和音乐。压测包含连续射击、移动、怪群攻击、拾取与多只自爆，选卡在单独的播放测试中检查。

| 轮次 | 首次预热 ms | 调度 P95 ms | 调度 P99 ms | Audio.Thread 正值均值 ms | 采样峰值 |
|---|---:|---:|---:|---:|---:|
| 开 1 | 6.185 | 0.1775 | 0.3019 | 0.2562 | 0.65984 |
| 关 1 | 8.808 | 0.0051 | 0.0107 | 0.1588 | 0.44559 |
| 开 2 | 5.577 | 0.1580 | 0.2700 | 0.2206 | 0.68212 |
| 关 2 | 15.827 | 0.0040 | 0.0091 | 0.1267 | 0.44559 |
| 开 3 | 8.850 | 0.1490 | 0.2352 | 0.2077 | 0.65323 |
| 关 3 | 15.293 | 0.0039 | 0.0103 | 0.1401 | 0.44559 |

- 各轮调度 P95 均低于 0.3 ms。6 轮共 21,600 个采样帧，音效请求和 LateUpdate 测量段均未记录到 GC.Alloc 事件。调度耗时不含整帧的其他逻辑。Audio.Thread 取 Unity 标记的正值均值，包含音乐，不能直接换算成设备占用率。
- 37 条音效的运行时对象合计 4,375,552 字节。含音乐的 Audio Used Memory 峰值 7,199,631 字节。压测中 Player、World、Danger、Ambience 的峰值分别为 5、7、4、1。
- 初测同步预警叠加时混合峰值最高 1.420。加入同帧分摊后，3 轮开启音效的双声道采样均未发现绝对值达到 1 的样本。该结果限于本次负载与采样窗口。四拍原始峰值为 −19、−17、−15、−13 dBFS。10 秒草甸循环首尾相邻样本的最大跳变为 0.00559。按 0、90、180 ms 叠加升级音与三张卡原始音频和事件增益时，线性峰值为 0.219，未计音乐和其他声音。
- 在未接入音效的基线工程也复现了普通露珠测试的采样误差。30 Hz 将约 242 ms 的动画尾段量化为 267 ms。仅将该段测试采样提高到 60 Hz，保留 140–260 ms 的判定范围和原游戏时序。

**Windows 交付检查**　已构建 11 个启用场景，主菜单版完成启动检查。独立四关测试包通过 Map08 → Map03 → Map02 → Map01。主菜单版不包含自动过关、压测或录音脚本。编辑模式回归、设置、存档、敌人攻击、露珠及磁吸拾取、选卡、战斗 HUD 和靶场检查均通过。原始记录见本机 `workspace/Logs/SfxVerification-20261228/`。

**混音录音**　另用诊断包在 Map01 按固定时间触发全部 17 条规则，音乐和音效均为 100%。通过监听器连续记录 60 秒、48 kHz、双声道，共 5,760,000 个采样值。峰值 0.62286（−4.11 dBFS），绝对值达到 1 的采样数为 0。四次侧向预警所在的一秒内，目标侧声道电平均高于另一侧。试听文件只在两端各做 10 ms 淡化，未归一化。该段用于混音复听，不作为性能计时样本。

**人工复听**　在默认音量下分别用耳机和外放检查视角贴墙射击、迎面和侧后方自爆、磁吸拾取接连升、快速跳过、连续 60 秒草甸接缝。需要试听后再决定是否调整增益。当前测试未覆盖所有设备和主观听感。
