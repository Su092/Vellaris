# 游戏多语言维护

## 切换与存档

从主菜单或暂停菜单进入 **设置 → 游戏性（齿轮）→ 语言 / Language**。左右切换时设置页预览目标语言，点 **保存** 后当前界面一起更新。点 **返回** 或按 Esc 放弃本次修改。恢复默认后保存会回到跟随系统。

语言偏好随其他设置保存在 `Menu.Options.v1`，所有存档共用。缺少该字段的旧设置默认跟随系统。系统简中和繁中分别使用对应中文，其他系统语言使用英文。游戏内容使用原 ID，旧存档的中文流派、胜负字段会在读取时兼容处理。语言切换本身不写游戏进度。

## 在 Excel 中校对

1. 在 Unity 的 **Tools → Localization → Export workbook...** 导出最新的 `.xlsx`。可以按模块筛选或对整行排序。
2. 只编辑浅绿色的 **D 列 zh-TW** 和 **E 列 en**。C 列是简中原文，配件描述的原始数值和等级组合列在 F 列。请保留键、列名、原文和版本列，避免将译文写错位置。
3. 保留 `{0}`、`{1}`、`{0:0.#}` 等占位符及其格式，可以调整顺序。配件的每组数值均来自平衡表，百分号跟随对应参数。换行可用单元格内换行或 `\n`。用纯文本，避免公式和制表符。
4. 退出播放模式后用 **Tools → Localization → Import workbook...** 选择文件，确认变更条数后导入。空译文、重复或缺失的键、原文或版本冲突、占位符错误、配件数值差异和缺字会中止导入。若项目已修改，请重新导出并合并对应行。
5. 用 **Tools → Localization → Validate translations** 校验，再进入游戏核对长文和按钮。提交实际变更的 TSV，工作簿只用于交换。

## 文案来源

运行时读取 [Resources/Localization](Assets/_Game/Resources/Localization) 中的 UTF-8 TSV。表头的 `id` 在所有文件中唯一。UI 表直接维护三种语言，内容表的简中来自已有数据。

| 文件 | 范围 | 简中来源 |
| --- | --- | --- |
| Menu、Settings | 主界面、存档、暂停、角色交互、设置、按键 | 表内 `zh-CN` |
| Battle、Shop、Equipment、Progression | 战斗与靶场、奖励、商店、合成、装配、养成、契约 | 表内 `zh-CN` |
| Catalog | 武器、流派、角色和问候、魔法物品、契约内容 | Weapons、Trials、PlayerRoster、Preparation、ExchangeContract |
| Parts | 配件名称、标签、简短和详细描述 | [PartsText.tsv](Assets/_Game/Resources/Balance/PartsText.tsv) |

添加文案时先在源表补充稳定键。普通文本使用 `Loc.T`，带参数使用 `Loc.Format`，有原始简中文本的内容走 `GameText`。配件格式化先放回数值组，再按等级渲染，沿用原有高亮。存在简中来源时，缺失的译文回退简中。缺少整条 UI 键会在控制台告警并显示占位符。

固定 UGUI 标签用 `LocalizedText.Bind`，按钮用 `LocalizedText.Button`。按钮以及存档、暂停标题统一用猫啃什锦黑动态显示三语文本，关闭模拟加粗。单独的按钮文案可以用 `LocalizedText.Bind(label, key, buttonFont: true)`。动态组件在打开时更新，常驻界面在语言变化时清除显示缓存。正文与按钮字体在 [Fonts.asset](Assets/_Game/Resources/Localization/Fonts.asset) 指定。

## 验证

- 编辑器批处理可用 `-batchmode -nographics -quit -executeMethod LocalizationCheck.Run` 检查词条、字体、配件各级数值与旧存档样例。
- 另开项目副本，使用 `-batchmode -executeMethod LocalizationPlayCheck.Run` 检查主菜单预览、取消和保存、流派选择、暂停设置和靶场刷新。该测试会自行退出，启动参数中省略 `-quit`。
- 修改长文后建议核对 50%、100%、200% 字号下的设置页、流派卡、商店、宝箱和装备详情。
