# 维拉里斯（Vellaris）

项目中文名为「维拉里斯」，英文名为「Vellaris」。Unity 产品名为 `Vellaris`，Windows 正式构建文件为 `Vellaris.exe`。角色「青瓷」及其资源标识保持不变。

Windows 首次读取存档时，若新产品目录下尚无 `Saves` 文件夹，会从同一公司目录下的 `Balabababa/Saves` 复制原有 6 个槽位中存在的 JSON 文件。旧文件保留。已有新存档目录时跳过导入。PlayerPrefs 设置按新产品名独立存储。

开发维护请先看 [实施记录与 TSV 改表流程](IMPLEMENTATION_REPORT.md) 和 [通用功能入口登记表](COMMON_FUNCTION_REGISTRY.md)。编辑模式下使用 `Tools/Validation/Project Regression (Edit Mode)` 检查数据、业务入口、HUD 与资源。

用 Unity 打开本仓库根目录。参考素材、预览、验证工具和构建产物集中在 `workspace/`。

## 靶场

从主菜单右下角点击「靶场」进入[独立练习场景](Assets/_Game/Res/Scene/Arena/Arena_Scene_PracticeRange.unity)。场内没有波次、首领和关卡奖励。按 Esc 暂停，可选择返回主菜单。离开后清空靶场装配和记录。

| 输入 | 功能 |
|---|---|
| B | 打开或收起装配。选择取用等级后，点击下方道具可反复取用，点击已装备道具可卸下。拖动可指定槽位或替换，至少保留一枚弹芯。 |
| Q | 循环切换十二把可用武器。装配页左右箭头也能切换，每把枪单独保留装配。 |
| T | 清零所有靶的统计和已有异常状态。在途弹体、召唤物和持续场仍会造成新的命中。 |
| F8 | 切换技能图标风格。按 B 打开装配后，也可点击底部的图标风格按钮对照整套图标。 |

每只稻草人上方显示最近 1 秒的伤害。右上角统计三靶同一时间窗内的总秒伤、最高总秒伤和累计伤害。暂停与装配时不计时。换枪不清零，可先等持续效果结束再按 T 比较不同组合。稻草人固定不死，记录完整命中伤害。达到普通近战怪的生命阈值时模拟击杀接力，无击杀奖励。

## 四图闯关

每局在开始房间第一次进门时，从地图池中等概率抽取 4 张不重复的战斗地图作为初始路线。双门可以改选下一张地图，仍然只走 4 关，已去过的地图不会重复。当前地图池包含 Map01–08。菜单、开始房间和行走测试不占名额。

| 地图 | 场景特征 | 本图 Boss 条件 |
|---|---|---|
| Map01 | 草甸 | 8 分钟或击败 3 只精英 |
| Map02 | 紫色弯月 | 6 分钟 |
| Map03 | 蓝色水母 | 8 分钟或击败 3 只精英 |
| Map04 | 青绿嫩芽 | 6 分钟 |
| Map05 | 红色石门 | 6 分钟 |
| Map06 | 冰雪森林 | 6 分钟 |
| Map07 | 荒漠峡谷 | 6 分钟 |
| Map08 | 奇幻森林 | 6 分钟 |

在开始房间自由移动时按 F12 打开地图测试面板。点击预览或按 1–8 进入对应地图，按 0 随机选图。主键盘和数字小键盘均可使用。面板也保留战斗靶场入口。按 F12 或 Esc 关闭面板。地图测试只打一关，重开保留所选地图，不写入存档或永久解锁。

**技能图标测试**　在 F12 面板点击「图标」按钮，或在面板、靶场和战斗中按 F8，切换粉蓝贴纸风和田园蜡笔风。按钮显示当前风格。选卡和背包打开时可直接切换。选择跨场景保留，重新启动游戏后恢复粉蓝贴纸风。如果 F8 已绑定其他操作，请使用面板按钮。

两套素材覆盖 P02–P46。粉蓝贴纸风沿用 [Common/Icon](Assets/_Game/Res/UI/Common/Icon)，田园蜡笔风放在同目录的 `Crayon/`，文件名均对应 `Parts.tsv` 的 `iconKey`。新增或更新后可通过 `Tools/UI/Sync Item Choice Icons` 同步引用，运行 `Tools/Validation/Part Icon Styles` 检查两套绑定。

前三关击败 Boss 后清场，从五张不同的配件卡中选择两张。再次点击取消选择。背包空位不足时，可先整理合成或确认要替换的旧配件。领奖后有 80% 的概率生成一扇传送门，20% 的概率生成两扇。无框旋涡的边缘会起伏，门面、光柱和小地图标记使用目标地图的配色。双门分别通往原定下一张地图和另一张未去过的地图。超出小地图范围时图标停在地图边缘。靠近想去的门按 F 进入，读档保留已生成的选择。第 4 关击败 Boss 后只出现一扇琥珀色的回程门，进门前仍可自由活动和存档。

进门时，旋涡从门所在的位置放大铺满屏幕，替代普通加载画面。最后一关进门后才结算，结算页显示在旋涡上，酒馆在后台预加载。点击「返回」后才切换到酒馆，旋涡从中心向四周消散。

过门保留生命、等级、经验、水源、背包、两套装配、当前武器、试炼模式、累计击杀和武器伤害。未开启的宝箱会移到下一关出生点附近，仍需靠近按 F 开启。切图后重建弹量和临时战斗状态。地图倒计时独立，暂停与结算显示累计战斗时间。若新图未能接收本局数据，按 R 重试同一目标，或按 Esc 返回开始房间。重开会重抽整局路线。

### 进入游戏

游戏从[开始菜单](Assets/_Game/Res/Scene/Arena/Arena_Scene_StartMenu.unity)启动。点击「新游戏」，或在按钮选中时按 Enter 或空格，先进入[开始房间](Assets/_Game/Res/Scene/StartRoom/StartRoom_Scene_Interior.unity)。用 WASD 移动、鼠标环视，靠近水晶球按 F，两道圆环会转至设定角度，随后各自缓慢上下浮动。房间承接菜单当前的昼夜进度。东西窗外的草坡、树石、天空与室内同步变色，昼夜每轮 90 秒，白天和夜晚各停留 27 秒，黄昏和黎明各过渡 18 秒。靠近瓷白色传送门按 F 进入本局第一关。直接在编辑器中运行战斗场景时，该地图作为测试首关。玩家生命归零时直接显示失败结算。胜利和失败结算页都可查看各武器造成的实际伤害。鼠标悬停在已装配的配件上可查看详情，点击「返回」回到开始房间。「退出」关闭游戏。

### 存档与续玩

「新游戏」和「流派体验」使用第一个空存档位，最多三份。首次创建时会继承本机原有的角色选择和战前配置。之后各档独立保存，靶场不占档位。「继续游戏」读取最近游玩的存档。「选择存档」可切换进度或删除存档。三个位置都占用时，请先确认删除一份旧存档，再返回主页新建。

战斗中每 10 秒、暂停、切到后台、返回主页和正常退出时都会保存。再次进入会恢复当前地图、玩家位置、敌人、波次、背包和待选奖励。飞行中的弹体和短暂特效不会保留。强制结束进程只能恢复到最后一次成功写盘的进度。胜利、失败或主动放弃后自动保存，继续时回到开始房间。

本地文件位于 `Application.persistentDataPath/Saves/slot-1.json` 至 `slot-3.json`。Unity 批处理测试入口为 `-executeMethod SaveSlotPlayCheck.Run`，使用独立临时目录。

### 设置

主菜单和暂停菜单共用本机设置。「保存」应用全部页签，「返回」放弃未保存的修改。「恢复默认」重置全部页签的草稿，保存后才生效。Esc 优先取消改键、收起分辨率列表或退出按键子页。

- **画面**　分辨率、窗口模式、30 / 60 / 140 FPS 或无限制。垂直同步跟随显示器刷新率，手动修改帧率会关闭同步。伽马矫正范围为 −100% 到 +100%，0% 保持原亮度。文字大小为 50% 到 200%，固定框内按可用空间适配。护眼模式降低场景饱和度。
- **音效**　主音量控制全局输出，后台静音在失焦期间生效。保存「音效音量」可单独调节青鳍哨开火、翻滚、敌人攻击与预警、死亡爆墨、露珠、升级选卡和 Map01 草地脚步与环境声。靶场用 V 切换视角试听青鳍哨。其余武器暂未配置发射音。[音效配置、试听与验证](AUDIO_SYSTEM.md)
- **场景音乐**　主菜单、大厅、战斗靶场和 Map01–08 各有一段循环音乐。首领出现时切入首领战配乐，击败后恢复当前地图的音乐。切换用约 1.35 秒交叉淡化，暂停时仍可听到音乐。只想关闭配乐时，将「音乐音量」设为 0 并保存。
- **操控及按键**　总灵敏度和水平、垂直分量相乘，可单独反转。辅助瞄准有四档，默认关闭。向下滚动进入「修改按键」，点击当前按键后按键盘或鼠标键，重复按键互换。快捷切换 1–3 对应装配列表内可用武器的顺序。首次读取旧版按键时，保留主要攻击和移动等操作的自定义按键，释放原切换键。使用道具、切换道具目前只派发输入事件，尚无对应玩法。
- **游戏性**　沉浸模式隐藏游玩时的 HUD，仍可按 Esc 暂停。伤害数字默认关闭，可选小号或大号。开启后，怪物受击时数字会上飘并淡出。同一目标从首次命中起 0.35 秒内的同类伤害合计显示，普通命中、暴击、灼烧等分开统计。特效透明度 100% 保留原效果，0% 隐藏适配的战斗特效。小地图可固定世界方向或随玩家转向。

在 Unity 批处理模式下使用 `-executeMethod StartMenuFlowCheck.RunSettings` 单独验证设置，主菜单流程检查也会执行该用例。

### 默认操作

| 操作 | 输入 |
|---|---|
| 移动、环视、冲刺翻滚、跳跃 | WASD、鼠标、左 Shift、空格 |
| 第一人称／右肩第三人称切换 | V |
| 主要攻击、装填 | 鼠标左键、R |
| 打开精英宝箱、使用升级台 | 靠近小地图标记的物件，按 F |
| 暂停 | Esc，或按住左 Alt 后点击右上角暂停 |
| 在升级台移动或交换配件 | 依次点击来源格、目标格 |
| 合成 | 依次点击两个同种同级配件，目标格升一级，最高三级 |
| 升级 | 拾取经验达到门槛后暂停，三选一。选中后存入背包，包满时可跳过 |

玩家初始生命 100，行走速度 3.0 米/秒，受击保护 0.25 秒。冲刺速度 5.5 米/秒，持续 0.65 秒，冷却 1.4 秒。跳高 1.3 米。基础拾取半径为 3 米，露珠、回血软糖和磁铁进入范围后飞向玩家，到身边再结算。升到下一级需要 `2L² + 5L + 8` 经验，等级上限 20。每只敌人的爆裂动画播放到 80% 时，原地生成一颗薄荷青露珠经验球，贴地轻浮，水珠随表面张力起伏。

击败非 Boss 敌人有 1% 概率掉落红蓝磁铁。拾取磁铁会吸来当时地图上已有的露珠、软糖和其他磁铁。满血或禁止治疗时，软糖留在吸取落点。宝箱、商店和升级台仍需手动交互。

基础半径和磁铁掉率分别由 `Player.tsv` 的 `pickupRadius` 与 `EconomyAndWorld.tsv` 的 `magnetDropChance` 配置。局外强化可调用 `Preparation.SetPickupRadiusBonus(米数)` 设置总加成并通过 `PreparationStore.Save` 保存，下局生效。具体强化途径待定。

Boss 与精英使用相同的珊瑚红描边，Boss 的描边较宽，间歇向上腾起。未开启的宝箱用金色光柱标记。精英或 Boss 成功出场后，环境用 3 秒转入夜景。最后一只精英死亡后恢复白天；击败 Boss 时，即使仍有精英存活，场景也会渐变回白天。

### 初始武器与射击

[PlayerRoster](Assets/_Game/Resources/PlayerRoster.asset) 的 `initialWeapon` 决定普通新局和首次进入靶场时的武器。新局根据 [Weapons.tsv](Assets/_Game/Resources/Balance/Weapons.tsv) 的 `defaultAmmoId` 选择一级弹芯，并遵守局外屏蔽规则。试炼使用预设，读档和过关沿用本局装备。酒馆内再次进入靶场保留此前试用的配置。

| 角色 | 初始武器 | 默认弹芯 | 开局特点 |
|---|---|---|---|
| 青瓷 | 青鳍哨 | 水滴弹 | 连续射击逐渐提高射速 |
| 兜盔 | 桃苞铃 | 梨花雨 | 近距离霰射，造成伤害可获得护盾 |
| 礼帽 | 飞花螺 | 蝶舞曲 | 追踪目标，击败敌人追加蝴蝶弹 |
| 三叶 | 叶耳笛 | 水花弹 | 范围爆炸，适合成群敌人 |
| 双角 | 双星叶 | 双旋叶 | 双叶命中同一目标有额外伤害，每八次攻击追加一次 |

所有机架均为全自动。普通弹芯按住持续开火，松开停止，换弹结束后仍按住会继续射击。配件附带的额外连发独立结算。

- 蓄光炮自带蓄力，按住蓄力，松开发射。普通弹芯仅在 [Ammo.tsv](Assets/_Game/Resources/Balance/Ammo.tsv) 对应等级的 `chargeUnlocked` 为 `true` 时开启蓄力。修改数值表后执行 `Tools/Balance/Validate & Build Balance Catalog`。
- 混装按当前轮到的弹芯判定。双发组合中有可蓄力弹芯时一起发射，普通同伴不获得蓄力增伤。接力触发的弹芯不占用输入。
- 万箭归宗沿用全枪蓄弹规则，按住储存多轮，松开齐射。撤装会取消未完成的蓄力。

可在 Unity 批处理模式运行 `-executeMethod S.EditorTools.Balance.BalanceRegressionCheck.CheckFireInput` 验证连射、蓄力、接力与双发。

### 宝箱与升级台

升级、首领奖励、商店上架与刷新、商店合成产物和精英宝箱基础候选都按单件稀有度权重抽取。权重见 EconomyAndWorld.tsv 的 weightCommon、weightFine、weightRare、weightEpic、weightAmmo。单件概率等于其权重除以当前候选池总权重，同一批选项不重复。精英宝箱随后升档，商店合成仍限同类。

击败精英后，折函宝箱掉在精英所在位置。靠近按 F，开箱动画结束后获得 120 点额外经验，从四件配件和一把武器中选取奖励，最多两件，也可以跳过。宝箱配件的稀有度比基础抽取结果提高一档，史诗封顶，弹药保留原类别。随后依次结算开箱经验触发的升级。Map01 的 Battle Session → World Rewards 可调宝箱经验，Elite Chest Pool 可指定升档前的基础候选配件，留空时使用常规配件池。

首个共鸣音叉升级台在开局后 20–25 秒的战斗时间内尝试放置。之后每 6.4–9.6 秒判定一次，成功率随等待时间提高。约 70% 的刷新间隔落在 48–72 秒，有可用空地时最晚 96 秒刷新。每次刷新优先在玩家附近寻找随机空地。小地图范围外有白色光柱指引；进入范围后光柱随水平距离逐渐淡出，在小地图半径的 20% 处消失。靠近后切换为特殊待机，按 F 可使用一次，打开装配界面，可在枪槽与 15 格背包之间移动、交换、合成配件。退出装配时释放冲击波。

### 刷怪参数

正式地图通过 [SpawnRules.tsv](Assets/_Game/Resources/Balance/SpawnRules.tsv) 配置。每行的 `mapId` 对应已加入构建的 `Arena_Scene_Map数字` 场景，`inMapPool` 控制入池。可用地图至少 4 张。`bossEliteKills` 为 0 时仅按时间触发。默认 `bossMaxCount=1`、`bossRepeatSeconds=0`。若开启多轮，前三关首轮领奖后可立即离场，也可等间隔结束再次挑战。最终关固定单次。改表后执行 `Tools/Balance/Validate & Build Balance Catalog`。

以下为 Map01 示例。前 480 秒按已过时间在线性曲线上取值，数量取整。到达目标时间后沿用末段密度。威胁从 0 升至 100，新刷出的敌人生命最高 ×1.8、伤害最高 ×1.4。菜单、背包和升级选择会暂停计时。

| Inspector 字段 | 默认值 | 作用 |
|---|---:|---|
| Start Count / End Count | 2 / 7 | 开局、末段每波尝试生成的普通怪数量 |
| Start Cap / End Cap | 14 / 72 | 开局、末段场上普通怪存活上限，每波最多填满剩余名额 |
| Start Interval / End Interval | 2.4 / 1 秒 | 开局、末段两波之间的时间 |
| Ramp Seconds | 480 秒 | 从开局密度、威胁增长到末段值所用的游戏时间 |
| First Elite / Elite Interval | 240 / 90 秒 | 首只精英时间及后续间隔，默认在 4:00、5:30、7:00 入场 |
| Boss At | 480 秒 | 到时或提前击杀 3 只精英后进入关底，停止新增精英，保留普通波次 |
| Near Radius / Far Radius | 20 / 21 米 | 以玩家为中心的刷怪环带；落点投到地形上，并检查边界、障碍和已占位置 |

普通怪的每波数量是目标值。存量已满或落点被挡时，实际刷出数可少于目标值。精英与 Boss 单独计数，找不到位置时后续帧继续尝试。默认 4 分钟时约为每波 6 只、上限 43、间隔 1.7 秒。

战斗中，普通怪、精英和 Boss 与玩家的水平距离超过外圈半径的两倍（默认 42 米）时，会分批移到行进方向左右各 60° 的刷怪环带内。方向按玩家实际水平位移计算，停步后沿用最近的行进方向，尚未移动时使用角色朝向。前方没有合法落点时稍后重试。移位保留血量、状态和攻击冷却，不增加场上数量，也不触发击杀或掉落。

### 敌人与装备

11 个敌人都按导入尺寸出场。普通波次从二级和三级敌人中按 [Enemies.tsv](Assets/_Game/Resources/Balance/Enemies.tsv) 的 `drawWeight` 抽取。二级总权重为 8，三级总权重为 6。精英阶段只抽取棘翼（HookneckCrest）和伞灵（HookcapTwin），关底只出角铠（HornGuard）。精英的珊瑚红描边沿整体剪影内缘绘制，墙体会遮挡描边。

环角（FinwheelSoft）和旋刃（FinwheelFins）各占 1 份普通权重。攻击时全身等比缩小，在环心发射一枚黑墨弹。发射成功后刚体分别后退 0.55 米和 0.65 米，遇墙缩短。收势后随机侧移 0.7–1.35 秒。软团（BoulderSoft）接近玩家后蓄势自爆，命中距离为 3.2 米。其余模型为近战。

敌人与青瓷使用同一套 `QingciLocomotion` 和 `QingciElasticMotion`。每只敌人独立采样角色待机、跑步与受击响应，由 `EnemyCharacterPose` 将参考骨架转换到模型空间。移动、转向和急停由当前速度及朝向驱动。`EnemyMotion` 负责各体型的重心、四肢、附属骨与攻击时序，死亡时从当前姿态过渡到各自的爆裂动画。

基础生命值为普通近战和远程怪 84、自爆怪 64、精英 145、Boss 1250。新刷出的敌人生命值随威胁最高升至基础值的 1.8 倍。普通怪掉 8 经验，精英掉 48 经验，玩家击杀普通怪时，每只独立有 0.5% 概率掉落心形软糖，精英必掉。软糖与经验球在爆裂动作播放到 80% 时分别出现。受伤时靠近可吸取软糖，恢复最大生命值的 50%，上限为满血。满血时软糖留在原地。敌人死亡时立即退出碰撞，在爆裂动作最后约 0.2 秒时掉落经验球。身体收缩后爆散，墨滴按体型在地面铺开，落定后约 2.86–3.86 秒内淡出。Boss 的死亡动作可在胜利界面继续播放。

青瓷开局持三孔笛，装有一级露珠芯与 50 发弹药。子弹与辅助配件共用枪槽，十二把武器暂时统一为 12 格。战斗 HUD 的三格预览随最近开火的槽位翻页，升级台显示全部可用槽。

击发按槽序读取子弹，枪提供基础伤害、射速、弹匣和换弹时间，子弹提供伤害系数、轨迹、作用时间与基础耗弹。升级奖励与宝箱提供子弹及辅助配件，升级台用于装配，同级同种物品可融合至三级。余弹不足以支付整次击发时进入换弹。[枪械属性](workspace/refs/Weapons/Weapons_GunAmmoBalance.md) · [九种子弹等级及耗弹](workspace/refs/Weapons/Parts_AmmoDesign.md) · [配件条目](workspace/refs/Weapons/Parts_Catalog.csv)

## 主角移动与动画

移动中按左 Shift 冲刺，冷却从触发时开始。平地持续同向输入约移动 3.575 米。松开方向键会停止主动位移，计时仍继续，剩余时间内可以转向和重新移动。冲刺不额外提供无敌时间，也不改变碰撞体。按 V 切换视角，越肩时青瓷收成球形，第一人称时手部下沉，镜头保持稳定。

在 First Person Walker 的 Battle Player View → Elastic Motion 下调整。Enabled 控制全身弹性姿态，Directional Steps 控制八向步态与脚底修正，Arm Pose 控制手臂姿态，Roll Enabled 单独控制翻滚外观。速度、持续时间和冷却由 [Player.tsv](Assets/_Game/Resources/Balance/Player.tsv) 控制，修改后执行 `Tools/Balance/Validate & Build Balance Catalog`。

用 Unity 批处理参数 `-batchmode -projectPath "项目路径" -executeMethod QingciMotionCheck.Run -qcAll -qcCapture -qcProfile` 检查 WalkTest 和 Map01 至 Map04。测试会自动退出，无需加 `-quit`。省略 `-qcAll` 可只跑练习场，或改用 `-qcMap Map04` 指定单张地图。单独使用 `-qcCompare` 在练习场以临时数据比较 A、B、C 三组参数，不写回表格。截图存入各自的 `Logs/Qingci/场景名/`，通过时日志包含 `QINGCI MOTION PASS`。

兜盔、礼帽、三叶和双角沿用青瓷的弹性节奏，按各自的腿长和站距计算步幅。加上 `-qcRoster` 可逐个角色检查所选场景，截图按角色 ID 分目录保存。与 `-qcAll` 合用时共检查 5 个场景、25 组角色与场景组合。测试只在批处理内切换角色，不会覆盖玩家选择。日志中的 `ROSTER MOTION` 记录平地采样的前跑步幅、脚底高度范围和最大网格边长拉伸比。

## 行走测试

打开 [行走测试场景](Assets/_Game/Res/Scene/Arena/Arena_Scene_WalkTest.unity)，点击 Play，聚焦 Game 视图即可操作。该场景供地图和动作验收。

出生点前方约 8 米有三只无敌练习敌人，可测试命中、击退、牵引和连锁效果。按 B 打开背包装配武器，再按 B 或 Esc 返回。背包开局含每种可用配件各一件，均为一级，另留两个空格。练习期间暂停常规刷怪。

## 室外地面与天空

打开 `Assets/_Game/Res/Scene/Arena/Arena_Scene_Day.unity` 或同目录的 `Arena_Scene_Night.unity`，在 Game 视图看同一机位的日夜效果。地面白天为浅杏粉色（#D3A79F），夜间过渡到图 15 中较亮的紫色。白天天空、云带和山脊的调色取自图 16。

树与岩石共享障碍物材质。第一人称相机的水平位置是同心圆的中心，每件障碍物以自身落地点采样距离。白天使用图 16 的环境色。8 米内使用深玫粉（#D44A74），36 米外使用豆沙粉（#D47C83），中间平滑插值。夜间沿用同一距离范围，近处障碍物使用深紫色（#2B014B），远处障碍物使用中间紫色（#512174），地面使用三者中最亮的紫色（#822B86）。三组主色和背光色均取自图 15。地面、近景和远景的每种主色各配一个相近的背光色，由场景中唯一的方向光 Arena Sun 决定亮面与背光面。地面和草面共用树石投影缓存。每个投影纹素从 4 × 4 个子采样求出轮廓覆盖率，近景按屏幕像素细化边缘，远景按屏幕占用范围读取较低分辨率的缓存。阴影内部跟随投影物的主色，与本体同步响应相机距离和昼夜过渡。距离参数位于障碍物材质的 Near Radius 和 Far Radius。

活动区以地块中心为圆心，默认半径 104 米。选中 Ground，在 LandscapePlayArea 中调整 Radius，行走边界、地面灰线和草丛分布会一起更新。草丛按固定种子铺满圆内各方向，局部疏密随位置变化。灰线外默认再种植 16 米，最外侧 8 米逐渐变疏。可在 Ground 的 LandscapeGrassField 中调整 Outer Extension。每簇由四条零厚度圆头草片组成，根部贴地，朝向当前摄像机；草尖按世界坐标错开风摆相位。草根按所在坐标使用地表的受光色、背光色和树石投影色，并随地表一起过渡昼夜。草尖在同一对色阶内轻微变化。

四个树石模型含 UV 和材质槽。树干使用胶囊碰撞，岩石使用静态网格碰撞。三个场景共用 `Assets/_Game/Res/Model/Prefabs/Arena_Prefab_ObstacleGrove.prefab`。地形和障碍物布局由 `OutdoorLandscapeBuilder` 烘焙。

从其他已保存的场景运行编辑器菜单 `S/Environment/Bake Ground and Sky Previews` 可重建两景、网格和材质，并将日景与夜景 PNG 输出到 `workspace/refs/Landscape/`。

青绿麦地使用青绿色天空、黄绿色地平线和麦黄色近地，树石与投影沿用近深远浅的双色阶。

完整过渡默认用 3 秒游戏时间，随游戏暂停。组件的 `TargetIsNight` 记录昼夜目标，`TargetIsGreen` 记录是否选中青绿麦地。`NightBlend` 和 `GreenBlend` 分别表示画面中的夜色和青绿权重，二者均为 0 时为日景。阶段与 Boss 事件由宿主发出，核心规则无需引用 Unity。

## 青瓷玩家资产

青瓷在 Unity 中使用 Generic 骨架，模型导入比例为 1，1 个 Unity 单位对应 1 米。象牙白身体和青绿色眼部使用[青瓷材质](Assets/_Game/Res/Material/Player/Battle_Material_Qingci.mat)与[颜色贴图](Assets/_Game/Res/Texture/Player/Battle_Texture_Qingci.png)。

| Unity 资源 | 用途 |
|---|---|
| [Battle_Model_Qingci.fbx](Assets/_Game/Res/Model/Player/Battle_Model_Qingci.fbx) | 玩家网格、骨架和掌端修形 |
| [Battle_Model_QingciHands.asset](Assets/_Game/Res/Model/Player/Battle_Model_QingciHands.asset) | 第一人称手部，共用青瓷骨架、持握动画和分色材质 |
| [Battle_Animation_QingciRunGrip1H.anim](Assets/_Game/Res/Animation/Player/Battle_Animation_QingciRunGrip1H.anim) | 右手持握跑步，24 FPS，0.75 秒循环 |
| [Battle_Animation_QingciIdleGrip1H.anim](Assets/_Game/Res/Animation/Player/Battle_Animation_QingciIdleGrip1H.anim) | 右手持握待机，24 FPS，3 秒循环 |

## 青瓷武器资产

靶场与装配页按 [Weapons.tsv](Assets/_Game/Resources/Balance/Weapons.tsv) 的启用顺序切换 12 把武器。调整配置后更新 Balance Catalog。若更改武器顺序或预制体引用，同时重建升级台，并运行 Balance TSV Parity 核对绑定。

- [模型](Assets/_Game/Res/Model/Weapons) 使用 `Battle_Model_<资源名>.fbx`，单位为米，导入比例 1，右手握点为原点，朝前 +Z、朝上 +Y。每把只有一个网格，无 LOD。
- [手持预制体](Assets/_Game/Res/Model/Prefabs) 使用 `Battle_Prefab_<资源名>`。`GripRoot` 是预制体的直属子节点，模型与发射点 `Muzzle` 随它运动。`BattleHeldWeapon.motionData` 引用各武器的[程序动画数据](Assets/_Game/Res/Animation/Weapons) `Battle_Motion_<资源名>.bytes`，由 `QingciWeaponMotion` 根据战斗状态驱动。
- 01–11 共用 QingciWeaponGlaze，12 蝶翼螺独立使用 ButterflyConchTrim 与 ButterflyConchSpiral。调整螺纹可单独替换[螺壳贴图](Assets/_Game/Res/Texture/Weapons/Battle_Texture_ButterflyConchSpiral.png)。
- 槽数、基础伤害、弹匣容量、换弹时间和射速按机架分别配置。弹芯系数另计。武器编号用于装配、存档和伤害统计，初始弹芯取自 `defaultAmmoId`。保留旧档的五个核心编号。新编号 48–54 只用于武器，不进入配件池。

| 编号 | 武器 | 资源名 | 存档编号 | 默认弹芯 |
|---|---|---|---|---|
| 01 | 三孔笛 | ThreeHoleFlute | DewCore | DewCore |
| 02 | 双齿夹 | TwinFangClamp | FocusCore | FocusCore |
| 03 | 荚铃 | SeedPod | SeedCore | SeedCore |
| 04 | 花冠 | FlowerHorn | HornCore | HornCore |
| 05 | 风叶果 | WindLeafFruit | GrenadeCore | GrenadeCore |
| 06 | 水母 | Jellyfish | JellyfishFrame | DewCore |
| 07 | 月牙杖 | CrescentStaff | CrescentStaffFrame | DewCore |
| 08 | 铃兰杖 | LilyBellStaff | LilyBellStaffFrame | DewCore |
| 09 | 叶耳笛 | LeafFlute | LeafFluteFrame | DewCore |
| 10 | 藤花号 | VineHorn | VineHornFrame | DewCore |
| 11 | 双星叶 | TwinStarLeaf | TwinStarLeafFrame | DewCore |
| 12 | 蝶翼螺 | ButterflyConch | ButterflyConchFrame | DewCore |

九种子弹的飞行网格、命中效果和待补枪械动作见[战斗表现清单](workspace/refs/Weapons/Weapons_VFXInventory.md)。

下表列出枪械搭配对应弹芯时的外观与命中表现。

| 武器 | 弹药与命中表现 |
|---|---|
| 风叶果 | 抛射大水珠榴弹，全程受 1.35 倍场景重力加速。撞障碍物后保留 50% 的相对速度，撞敌人后保留 20%。落地时随机扬起高水冠、低矮宽幅水花或五瓣大水滴。最后一滴落地后，水迹摊开、停留并在原地收尽。各等级基础伤害半径 5.5 米 |
| 双齿夹 | 按住左键发射抖动的聚焦光束，优先锁定准星附近可见的敌人。锁定框占视口宽 17.5%、高 26%，目标出框或被遮挡时重新选取。锁定后光束落点在目标身上小范围游移，每次伤害脉冲在实际落点亮起火花并扩散双圈波纹。每次命中叠加 1 层聚焦，满 8 层清空层数、造成额外伤害并放大火花。敌人死亡时，剩余层数转给离它最近的存活敌人，合并后最多 7 层。没有其他敌人时层数清空。 |
| 花冠 | 涟音芯发射三圈声波，最多扫过五个目标。 |
| 荚铃 | 五个壳孔轮流发射细小籽弹，基础射速为每秒 9 次，命中时调用普通水滴弹的泼溅和留痕，线性尺寸为普通效果的 60% |
| 三孔笛 | 原有水滴弹，命中敌人播放液滴飞散，击中场景同时留下短暂泼痕 |

武器预制体的 `BattleHeldWeapon.round` 引用[弹种配置](Assets/_Game/Resources/BattleRounds)，其中保存发射形态、飞行网格和命中网格。荚铃的飞行网格沿用 `QuickSeed`。

## 通用接口表

| 用途 | 入口 | 接入约定 |
|---|---|---|
| 地图与开局 | `S.Battle.BattleSession` | 场景宿主持有地图、相机、模型与基础动作、三种材质、HUD 预制体。`MapRoute` 负责抽取，`RunContext` 交接局内数据，`BattleSession` 负责绑定当前场景。Windows 使用 Direct3D 11，Game 视图与 Windows 包体默认 1920×1080。 |
| 玩家控制 | `LandscapeWalkTest.BindBattle`、`PlayerDef` | 共用室外碰撞与活动边界；游戏模式处理跑跳，输入由宿主状态授权。 |
| 时间、刷怪与威胁 | `SpawnRules`、`RunDirector.Tick`、`Pressure / WaveSize / Cap / Interval` | 输入游戏时间步长与普通存活数，输出普通波量、到期精英数及单次 Boss 事件。时间单位为秒。 |
| 基础 AI 与命中 | `BattleEnemy.Init / Hit`、`EnemySpec` | Roster 指定模型、普通权重池、精英池或关底首领、攻击类型、尺寸、朝向及归一化命中时点。每种模型绑定自己的 Death Burst。移动碰撞与受击共用静止网格长宽高 90% 的实体盒。密集的敌人沿地面分离，地形决定地面高度，Foldwing 在离地约 1.6–1.9 米处悬飞。死亡只结算一次，动画结束后可回收模型。 |
| 死亡泼墨 | `EnemyInkSplash.MeasureBody / Spawn` | 以完整模型尺寸缩放墨滴和落点范围。开局离屏预渲染。卫星墨滴沿抛物线命中地形或周边场景模型，排除敌人，附着后跟随接收表面并淡出。 |
| 玩家受伤、击杀与结算 | `BattleSession.DamagePlayer / EnemyDied / Restart` | 管理受击保护、掉落、胜败及重开。Boss 使用本次生成的身份判定。 |
| 发射与装填 | `GunRuntime.Tick / Trigger / TryFire / StartReload / Refresh`、`BattleProjectile.Launch` | 核心输出单发伤害、速度、半径与射程；场景执行连续球形检测，地图挡弹，友军阵营过滤。装备变化后刷新弹容。 |
| 经验、升级和奖励 | `BattlePickup.Drop`、`BattleSession.Collect / Choose`、`RunState.AddXp / Roll / TakeReward` | 角色拾取后计经验；连升多级逐次选择；背包满时保留待领奖励。 |
| 背包与合成 | `RunState.At / Move`、`ItemFusion.CanMerge` | 0–11 为枪槽区，当前统一启用 12 格，12–26 为背包。统一处理移动、交换、合成和最后一枚已装备子弹保护。 |
| 战斗菜单 | `BattleMenus.Bind`、`BattleSession.OpenStationLoadout / Resume` | 暂停、升级、装备整理和结算时启用。 |
| 战斗 HUD 视图 | [Battle_Prefab_ArenaHud](Assets/_Game/Res/UI/Prefabs/Battle_Prefab_ArenaHud.prefab)、`S.Battle.UI.BattleHudView` | Map01 开局实例化并绑定玩家。计时器显示距 Boss 出场的剩余时间，右下三格对应前三个装备格。子弹造成伤害时，双弧外侧的四枚描边斜标内收淡出，连射交替强调两组对角线，击杀显示珊瑚红，敌人出生和死亡时同步小地图。用 `SetHealth / SetExperience / SetBoss / SetAmmo / SetTime` 更新数值，数字采用 Baloo 2 ExtraBold 800。道具槽使用 `SetSlot`，命中反馈使用 `ConfirmHit(bool lethal = false)`，小地图使用 `SetMapPlayer / AddMarker / RemoveMarker`。暂停通过 `PauseRequested` 通知宿主。素材位于 `Res/UI/ArenaHud/`。 |
| 环境与边界 | `LandscapeDayNight.SetNight`、`LandscapePlayArea.ClampPosition` | 地图支持昼夜调色及青绿麦地配色（`LandscapeDayNight.SetGreen`），角色与生成位置使用同一圆形边界。 |
| 草地与投影 | `LandscapeGrassField.PlantedArea / RegionArea`、`LandscapeShadowLight.RefreshCasters` | 查询种植面积；编辑树石布局后刷新投影缓存。 |
| 帧时间诊断 | `Tools → Battle Diagnostics`、`workspace/tools/battle-frame-trace/run.ps1` | 在当前对局录制 30 秒，或用独立播放器自动对照移动、射击、击杀和密集敌群。日志保存在 `workspace/Logs/BattleFrameTrace/`。[复测说明](workspace/tools/battle-frame-trace/README.md) |

## 沿用的制作约定

- **目录与命名**　游戏资源进入 `Assets/_Game/Res/<大类>/`。每个大类下最多一层子目录，预制体放在所属大类的 `Prefabs/`，例如 `Res/Model/Prefabs/`。模型、贴图和 UI 分别归类，UI 按页面整理，跨页面素材进 `Res/UI/Common/`。脚本放在 `Assets/_Game/Scripts/<职责>/`。新制作资产按「使用场景_资产类型_资产名称」命名，例如 `Battle_Model_Cloudling`。非 UI 配件资产沿用 `Parts` 前缀。
- **UI 素材**　文件名用 `使用场景_素材类型_素材名称`。跨页面复用的素材用 `com`，专用素材用页面或场景名。底框用 `board`，按钮底图用 `btn`，按钮上的独立图标仍用 `icon`；另有 `bar`（条形图）、`atlas`（图集）、`logo`、`mat` 和 `shader`。例如 `com_icon_AmmoWaterDrop.png`、`Shop_btn_Refresh.png`、`ArenaHud_board_MapBase.png`。通过 `Resources.Load` 加载的素材保留在 `Resources/`。改名时连同 `.meta` 移动，并同步更新按名称或路径加载的代码。
- **3D 资源检查**　核对模型轮廓、变形部位拓扑、UV 接缝和材质分配。动画角色还需检查骨骼、蒙皮权重及动作中的压缩、伸展与回弹。
- **2D 制作**　项目所有 AI 生图与参考图改绘统一使用 [APIMart MCP 项目入口](apimart-mcp/README.md)，模型固定为 `gpt-image-2-ext`，保留参考与生成记录。后续交付逐项登记用途、最终路径、关联接口和实机验收结果。
- **动效选用**　后续新增或替换动效时，先查 [PixelFX 本地效果库](workspace/refs/pixelfx/src/fx)。有合适效果就优先使用，可按项目配色和触发时机调整，导出序列帧用于 HUD、命中闪光等表现。需要从多个角度观察的立体效果，优先参考对应样例的运动节奏，再用 Unity 网格或粒子实现。
- **HUD 暂定风格**　参照粉色场景中的粗圆白字、红色生命条、青蓝经验条和彩色配件图标，默认拉丁字体使用 Baloo 2。
- **视觉方向**　以图 16 的暖杏天空和图 15 的紫色夜空为标尺；日景使用杏色地面和粉色树石，夜景使用较亮的紫色地面，树石由近处深紫过渡到远处中间紫。大面积环境控制明暗与饱和度，亮色集中在交互、命中和预警处。我方角色和子弹用白色，敌方用黑色，UI 用简洁纯色边框。
- **已知 UI 问题**　部分图像的透明边缘、九宫切片拉伸有异常，目前仅登记。后续处理时按页面补记具体资源、目标显示尺寸及复现截图。

### 过程文件清理规则

- **制作期间**　将一次性导出件、验证工程和逐帧渲染放在本次任务专用的临时目录。验收失败时，保留复现问题所需的文件。
- **导入验收**　从 Unity 正式资源路径重新加载模型或预制体，检查网格、材质和动画绑定，实际播放本次交付的动作。
- **清理范围**　验收通过后，删除本次任务产生的临时工程、一次性脚本、重复导出件、逐帧截图和调试日志。保留正式导入件、交付的概念图和最终预览，以及制作约定要求的参考和生成记录。
- **删除前后**　逐项核对待删路径及用途。清理 `Assets/` 内的临时资源前，检查序列化引用和按路径加载的代码。删除确认无依赖的临时资源时，一并删除其对应的 `.meta`。只清理本次任务专用的文件或子目录。清理后复查交付文件及引用，并在交付说明中写明归档位置和已清理的内容。

### 子弹与命中特效导入规则

**按弹种绑定命中效果。** 导入新弹种时，将飞行弹体和命中效果一并登记到该弹种。命中时按实际发出的那一发子弹选择效果。若有随机变种，从该弹种绑定的变种中抽取。不同弹种可以使用各自的表现方式。需要相同效果时，显式引用同一份资源。

发射时记录本发的弹种引用，普通飞行命中和枪口被遮挡时的即时命中都使用这份绑定。在 Map01 交替发射两种效果不同的子弹，检查切换装备后仍在飞行的子弹、以及对象池复用后的下一发，各自播放发射时绑定的效果。

#### 现有水滴弹的泼溅效果

以下网格、形态键、入射角和留痕时长仅适用于水滴弹的泼溅效果。三孔笛和当前敌方远程弹均显式引用 `Battle_Round_WaterDrop`。

- **运行时网格**　弹体网格放入 `Assets/_Game/Res/Model/Battle/`，命名为 `Battle_Model_<名称>.asset`。飞行弹体使用立体网格，本地 +Z 指向飞行前方。以 `ShotDrop` 为尺寸基准，运行时会按弹径缩放。
- **材质与动画**　弹体、飞散液滴和接触面泼痕均使用发射方材质。UV 对准角色贴图的身体色块，我方取青瓷身体白色，敌方取炭墨色。Shader 负责表面颜色与光照，命中动画由 `BattleImpactSplash` 驱动网格形态键。
- **命中网格**　液滴和泼痕分别导出，以接触点为原点，本地 +Y 沿表面外法线，方向性网格的 +Z 指向沿表面甩出的方向。每个网格内的形态键保持相同顶点顺序，导出法线，并让包围盒覆盖完整展开姿势。脚本按索引 0、1、2 播放，液滴依次为 `Crown → Spray → Disperse`，泼痕依次为 `Crown → Spray → Settle`。

在 `Battle_Round_WaterDrop` 弹种配置中绑定下列 Mesh。表中资源名省略了共同的 `Battle_Model_` 前缀和 `.asset` 后缀。

| 字段 | 当前网格 | 接入要求 |
|---|---|---|
| `flight` | `ShotDrop` | 双方共用弹体，分别从 `white` 和 `black` 取材质 |
| `sprayVariants` / `stainVariants` | 液滴 `EnemyHitSpray`、`Fountain`，泼痕 `Pool`、`Fork` | 两组各绑定至少一个有效的向四周展开的网格，运行时分别随机抽取 |
| `fanSpray` / `streakStain` | `Fan` / `Swipe` | 分别绑定朝 +Z 展开的扇形液滴和沿 +Z 拉长的泼痕，入射越斜，选中概率越高 |

**水滴弹验收**　在 Map01 用双方水滴弹正射地面，再从左右斜射同一面墙。正射时液滴围绕接触点散开，斜射时液滴和泼痕应沿弹道在表面上的投影偏移，左右换向时效果也随之换向。命中敌人只播放完整液滴泼溅（约 0.35 秒），地面和墙面保留泼痕至收尽（约 0.54 秒）。连续交替命中敌人和地面，检查对象池复用后的颜色、方向和留痕是否对应本次命中。

## 验证

在 Unity 批处理模式下运行 `-executeMethod MapProgressionCheck.Run`，由测试自行退出。覆盖 24 种排列、重复触发、满包替换、四关连续切图、加载重试与最终结算。`S.EditorTools.ArenaBuildGuard.BuildWindows` 将 Windows x64 包输出到 `Builds/FourMaps/`。

日常修改只运行覆盖本次改动及其直接受影响行为的测试。新增或更新的回归用例应能单独运行，并在同一次修改中接入对应的全量测试入口。接入时核对用例已被收录即可。全量测试和性能测试仅在用户明确要求时运行。

`dotnet run --project workspace/tools/loadout-tests -c Release` 直接编译游戏使用的核心源码。覆盖时间轴、并发上限、升级与背包、合成、五种枪型、九种子弹的三级数值与配件轮转。武器循环可运行 `workspace/tools/test.ps1 -Suite WeaponCycle`。Unity 场景验证另覆盖落点、碰撞、拾取、黑弹换位、自爆、精英与 Boss、胜败和重开。

HUD 字体、预制体和 Map01 运行时接入分别使用 `workspace/tools/test.ps1 -Suite HudFonts`、`-Suite ArenaHud` 和 `-Suite ArenaHudPlay`。这三项已纳入 `-Suite All`。
