# 音频资产目录与命名规范登记表（Audio Asset Registry）

参见[音效管理与验收](AUDIO_SYSTEM.md)、[开发方案](AUDIO_SYSTEM_PLAN.md)、[事件映射](Assets/_Game/Resources/Balance/SfxEvents.tsv)和[音源分组](Assets/_Game/Resources/Balance/SfxBuses.tsv)。

> **维护状态**　2026-12-28 首批 15 组事件、17 条规则、37 条 WAV 已接入 Unity 战斗及选卡界面。武器发射限青鳍哨，草地脚步与环境循环限 Map01。命中、受击及留静范围见文末。

---

## 1. 目录分层结构（`Assets/_Game/Res/Audio/`）

对齐 `Assets/_Game/Res/` 既有模块划分，覆盖当前首批及后续全量 66 组音效扩展：

| 子目录 | 职责范围 | 典型域前缀 | 当前入库数 |
| :--- | :--- | :--- | :---: |
| `Ambience/` | 战斗地图（`Map01`–`Map08`）、开始房间、主菜单环境底床与昼夜层 | `Arena_`、`StartRoom_`、`Menu_` | 1 |
| `Weapons/` | 12 把武器机架出膛、16 种弹芯飞行/蓄放、召唤物与元素状态层 | `Battle_` | 8 |
| `Player/` | 主角移动脚步、团起滑行、翻滚展开（及后续受击/护盾/护铃） | `Battle_` | 8 |
| `Enemies/` | 敌人挥击、远程射弹、自爆蓄势拍点、自爆释放、击败爆墨、精英与首领事件 | `Battle_` | 11 |
| `Battle/` | 战场掉落拾取（露珠经验、心形软糖、磁吸）、升级、宝箱、契约与结算 | `Battle_` | 3 |
| `UI/` | 升级选卡、装配台、水源商店、暂停与局外菜单交互音效 | `Battle_`、`Menu_`、`Common_` | 6 |

---

## 2. 资产命名规范

统一遵循工程 `Assets/_Game/Res/` 三段式命名契约：

```text
<Domain>_Audio_<Subject><Action>[<View/Sequence/Loop>][_<VariantIndex>].wav
```

1. **域前缀（`<Domain>`）**：限定为 `Battle`、`Arena`、`StartRoom`、`Menu`、`Common`，全工程仅使用 ASCII 英文 PascalCase，禁止空格与中文路径。
2. **类型标识**：固定为 `_Audio_`，与 `_Animation_`、`_Material_`、`_Model_`、`_Prefab_`、`_Shader_`、`_Texture_` 保持一致。
3. **资源主体对齐配置键**：武器统一采用 `Weapons.tsv` 中的 `weaponAssetKey` 主体名（如青鳍哨使用 `ThreeHoleFlute`，与 `Battle_Prefab_ThreeHoleFlute` 一致），第一/第三人称以 `1P` / `3P` 区分。
4. **随机变体 vs 有序序列严格区分**：
   - **随机/轮换变体池**：末尾使用下划线加连续两位数字 `_01`、`_02`…（源切段跳号如 `step1/3/6/9`、`U01/U03`、`xp1/xp3` 入库时统一规整为连续序号）。
   - **有序阶段或固定卡位**：紧贴动作词使用 `Beat01`–`Beat04`（自爆 4 拍递增预警）或 `Card01`–`Card03`（三选一错峰出牌），**不加**末尾 `_NN`，避免被通用变体加载器误作随机抽样。
   - **无缝循环资产**：动作词末尾标注 `Loop`（如 `Arena_Audio_AmbMap01MeadowLoop.wav`）。

---

## 3. Unity 6 `AudioImporter` 导入基线

工程 `ProjectSettings/AudioManager.asset` 输出采样率为 `48000 Hz`。入库母版均为 `48 kHz / 24-bit / Stereo` 无削波 WAV，`.wav.meta` 统一配置如下：

- `sampleRateSetting`: `PreserveSampleRate`（原生 `48000 Hz`，零重采样损耗）
- `compressionFormat`: `PCM`（消除有损编码帧填充带来的起音延迟与循环接缝咔哒声）
- `loadType`: `DecompressOnLoad` + `preloadAudioData: true`（首播零冷启动漏音，高密连射 0 CPU 解码尖峰）
- `forceToMono`: `false`（保留 1P/UI/环境立体声声像；3D 音源由 `AudioSource.spatialBlend` 控制空间衰减，运行时新增音源须挂载 `SettingsAudioChannel`）

---

## 4. 已入库音频资产清单（15 组 · 37 条）

| 子目录 | 工程规范资产名 | 事件 ID | 模式 | 时长 (ms) | 帧数 | 源文件名 | Unity GUID |
| :--- | :--- | :--- | :--- | ---: | ---: | :--- | :--- |
| `Ambience` | `Arena_Audio_AmbMap01MeadowLoop.wav` | `amb.grass` | Loop | 10000 | 480000 | `meadow.wav` | `bf062ae8feba02149941aec15e85f19f` |
| `Weapons` | `Battle_Audio_ThreeHoleFluteFire1P_01.wav` | `fire.main` | Variant | 151 | 7248 | `first1.wav` | `78e815f0f37d0944bad31fa56601b402` |
| `Weapons` | `Battle_Audio_ThreeHoleFluteFire1P_02.wav` | `fire.main` | Variant | 149 | 7152 | `first2.wav` | `65bd642553c966c45ab6995127b3c82a` |
| `Weapons` | `Battle_Audio_ThreeHoleFluteFire1P_03.wav` | `fire.main` | Variant | 140 | 6720 | `first3.wav` | `346b45e1eb5e5c94f8d81881045dc452` |
| `Weapons` | `Battle_Audio_ThreeHoleFluteFire1P_04.wav` | `fire.main` | Variant | 125 | 6000 | `first4.wav` | `622caa426dc44264e80204d5bbad89e9` |
| `Weapons` | `Battle_Audio_ThreeHoleFluteFire3P_01.wav` | `fire.main` | Variant | 175 | 8400 | `third1.wav` | `ec7df45f03745e04bb309a84adfb05e8` |
| `Weapons` | `Battle_Audio_ThreeHoleFluteFire3P_02.wav` | `fire.main` | Variant | 131 | 6288 | `third2.wav` | `3a1b950b6301d9c4eb13d73a6f99c146` |
| `Weapons` | `Battle_Audio_ThreeHoleFluteFire3P_03.wav` | `fire.main` | Variant | 125 | 6000 | `third3.wav` | `cddbd66e51575364380a3deb16117de2` |
| `Weapons` | `Battle_Audio_ThreeHoleFluteFire3P_04.wav` | `fire.main` | Variant | 152 | 7296 | `third4.wav` | `364ce1f4a91e9b74f955d1b37e2c4e5f` |
| `Player` | `Battle_Audio_PlayerRollStart_01.wav` | `move.roll` | Variant | 481 | 23088 | `R01.wav` | `eb7f02602949b1142b9615e42540ea8d` |
| `Player` | `Battle_Audio_PlayerRollStart_02.wav` | `move.roll` | Variant | 353 | 16944 | `R02.wav` | `a8d4cecdd958c0c4d9a9d67764ce8da5` |
| `Player` | `Battle_Audio_PlayerRollUnfold_01.wav` | `move.roll` | Variant | 220 | 10560 | `U01.wav` | `1fd26c1bf2d97c840ba6add287d78957` |
| `Player` | `Battle_Audio_PlayerRollUnfold_02.wav` | `move.roll` | Variant | 196 | 9408 | `U03.wav` | `ab0bfda85a3885140b6c3837bf72bd5f` |
| `Player` | `Battle_Audio_PlayerStepGrass_01.wav` | `move.contact` | Variant | 231 | 11088 | `step1.wav` | `ada077b2807c91b42a4c4e3f5492932a` |
| `Player` | `Battle_Audio_PlayerStepGrass_02.wav` | `move.contact` | Variant | 265 | 12720 | `step3.wav` | `f214ad97d074cce4f8b6178b1f81f98d` |
| `Player` | `Battle_Audio_PlayerStepGrass_03.wav` | `move.contact` | Variant | 292 | 14016 | `step6.wav` | `671a565dda2d5434f8359d04990329d1` |
| `Player` | `Battle_Audio_PlayerStepGrass_04.wav` | `move.contact` | Variant | 288 | 13824 | `step9.wav` | `fb4d6f01fd4274d429bd6b86a1182c2d` |
| `Enemies` | `Battle_Audio_EnemyBomberBlast.wav` | `enemy.blast` | Single | 525 | 25200 | `burst.wav` | `106ffce59f6e83244b314e9799e82edf` |
| `Enemies` | `Battle_Audio_EnemyBomberWarnBeat01.wav` | `enemy.warn` | Sequence | 212 | 10176 | `warn1.wav` | `b23c1fc1ac5562c44bae151dcd07c936` |
| `Enemies` | `Battle_Audio_EnemyBomberWarnBeat02.wav` | `enemy.warn` | Sequence | 189 | 9072 | `warn2.wav` | `cf127fa7ee66c864a820da734ea0754c` |
| `Enemies` | `Battle_Audio_EnemyBomberWarnBeat03.wav` | `enemy.warn` | Sequence | 170 | 8160 | `warn3.wav` | `21c7a135fb85c5649a3fdebe63fc9850` |
| `Enemies` | `Battle_Audio_EnemyBomberWarnBeat04.wav` | `enemy.warn` | Sequence | 155 | 7440 | `warn4.wav` | `c526b3a302ca81340a43c126bb51be56` |
| `Enemies` | `Battle_Audio_EnemyInkSplash_01.wav` | `hit.ink` | Variant | 352 | 16896 | `ink1.wav` | `176351295db741649bea9082faf9d470` |
| `Enemies` | `Battle_Audio_EnemyInkSplash_02.wav` | `hit.ink` | Variant | 320 | 15360 | `ink2.wav` | `a055851ae3918f546aafe7fb3e161ab1` |
| `Enemies` | `Battle_Audio_EnemyMeleeSwipe_01.wav` | `enemy.melee` | Variant | 320 | 15360 | `swipe1.wav` | `843562c0d6b230e43b0ebb20633a13f5` |
| `Enemies` | `Battle_Audio_EnemyMeleeSwipe_02.wav` | `enemy.melee` | Variant | 320 | 15360 | `swipe2.wav` | `5b71e9eaf6868314482d612e9380a736` |
| `Enemies` | `Battle_Audio_EnemyRangedShot_01.wav` | `enemy.shot` | Variant | 221 | 10608 | `shot1.wav` | `c68b21215858a7b47bf6dfe85d74ceea` |
| `Enemies` | `Battle_Audio_EnemyRangedShot_02.wav` | `enemy.shot` | Variant | 216 | 10368 | `shot2.wav` | `b26f52391e4e7a94dadc17501a33d3fe` |
| `Battle` | `Battle_Audio_PickupDewXp_01.wav` | `pickup.xp` | Variant | 263 | 12624 | `xp1.wav` | `d082ff52ac4472946af890e24e849b0d` |
| `Battle` | `Battle_Audio_PickupDewXp_02.wav` | `pickup.xp` | Variant | 291 | 13968 | `xp3.wav` | `36bc56dccb3b4f04e89c3bdf06408616` |
| `Battle` | `Battle_Audio_RewardLevelUp.wav` | `reward.level` | Single | 1824 | 87552 | `level.wav` | `837f6a2b563ea8f47a23b047f20b49df` |
| `UI` | `Battle_Audio_ItemChoiceBadgeFly.wav` | `card.fly` | Single | 382 | 18336 | `fly.wav` | `694c023e1cc0ba542aa5ca2db6399fd4` |
| `UI` | `Battle_Audio_ItemChoiceExit.wav` | `card.exit` | Single | 282 | 13536 | `exit.wav` | `65deca02f3c62ff4d883656f3aec4c64` |
| `UI` | `Battle_Audio_ItemChoiceRevealCard01.wav` | `card.reveal` | Sequence | 1078 | 51744 | `card1.wav` | `488124758a8e3f447a219401512c3580` |
| `UI` | `Battle_Audio_ItemChoiceRevealCard02.wav` | `card.reveal` | Sequence | 741 | 35568 | `card2.wav` | `d9ae92a64a1e0624ba52930787780029` |
| `UI` | `Battle_Audio_ItemChoiceRevealCard03.wav` | `card.reveal` | Sequence | 633 | 30384 | `card3.wav` | `48914bc6c785cfe4e9202cdf88e9e280` |
| `UI` | `Battle_Audio_ItemChoiceSelect.wav` | `card.select` | Single | 685 | 32880 | `select.wav` | `c70ed43319a28114e8e640ded22fd64f` |

---

## 5. 暂缓入库（命中及伤害相关 6 组 · 12 条）与留静约定

以下命中及受击伤害相关资产待听感定稿后按预留规范路径入库，当前**未放入** `Assets/_Game/Res/Audio/`：

| 事件 ID | 说明 | 源文件 | 预留工程规范路径 |
| :--- | :--- | :--- | :--- |
| `hit.body` | 命中 · 软触 1（命中及伤害相关（普通敌身命中）） | `body1.wav` | `Assets/_Game/Res/Audio/Enemies/Battle_Audio_EnemyHitBody_01.wav` |
| `hit.body` | 命中 · 软触 2（命中及伤害相关（普通敌身命中）） | `body2.wav` | `Assets/_Game/Res/Audio/Enemies/Battle_Audio_EnemyHitBody_02.wav` |
| `hit.body` | 命中 · 软触 3（命中及伤害相关（普通敌身命中）） | `body3.wav` | `Assets/_Game/Res/Audio/Enemies/Battle_Audio_EnemyHitBody_03.wav` |
| `hit.critical` | 幸运一击 1（命中及伤害相关（幸运一击暴击）） | `crit1.wav` | `Assets/_Game/Res/Audio/Enemies/Battle_Audio_EnemyHitCritical_01.wav` |
| `hit.critical` | 幸运一击 2（命中及伤害相关（幸运一击暴击）） | `crit2.wav` | `Assets/_Game/Res/Audio/Enemies/Battle_Audio_EnemyHitCritical_02.wav` |
| `hit.surface` | 落地 · 碎水 1（命中及伤害相关（打地打墙碎水）） | `stone1.wav` | `Assets/_Game/Res/Audio/Weapons/Battle_Audio_HitSurfaceWater_01.wav` |
| `hit.surface` | 落地 · 碎水 2（命中及伤害相关（打地打墙碎水）） | `stone2.wav` | `Assets/_Game/Res/Audio/Weapons/Battle_Audio_HitSurfaceWater_02.wav` |
| `player.bell` | 护铃抵挡（命中及伤害相关（护铃抵挡伤害）） | `bell.wav` | `Assets/_Game/Res/Audio/Player/Battle_Audio_PlayerBellGuard.wav` |
| `player.damage` | 自己受伤 1（命中及伤害相关（主角扣血受伤）） | `hurt1.wav` | `Assets/_Game/Res/Audio/Player/Battle_Audio_PlayerDamageHurt_01.wav` |
| `player.damage` | 自己受伤 2（命中及伤害相关（主角扣血受伤）） | `hurt2.wav` | `Assets/_Game/Res/Audio/Player/Battle_Audio_PlayerDamageHurt_02.wav` |
| `player.shield` | 护盾吸收（命中及伤害相关（护盾吸收伤害）） | `absorb.wav` | `Assets/_Game/Res/Audio/Player/Battle_Audio_PlayerShieldAbsorb.wav` |
| `player.shield` | 护盾破裂（命中及伤害相关（护盾破碎）） | `crack.wav` | `Assets/_Game/Res/Audio/Player/Battle_Audio_PlayerShieldBreak.wav` |

**评审确认留静项（不制作、不入库音频资产）**：换弹（`wpn_reload`）、切枪（`wpn_switch`）、射击模式切换（`wpn_mode_toggle`）、跳跃（`move_jump`）、视角切换（`cam_toggle`）。
