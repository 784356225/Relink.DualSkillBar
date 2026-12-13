# 四槽与变身能力：离线验证记录

范围：Steam 2.1.1（build 26700131），已核对原始资源并在离线训练场观测圣德芬。表格冷却为动作表参数，实测读数单独列出。

## 目前能确认什么

- 原版 `text_tips.msg` 的 `TXT_TIPS_BODY_BTL_ABILITY` 明确说明每人最多保留四个能力。`pl2100.msg` 只看到左、上、右、下四个 `AbilityActionId_` 字段；`pl2100_preset.msg` 中的七个预设各有四个 `abilityIDs_`。这说明原生配装按四槽设计，不能据此断定运行时只有四个计时器。
- [Steam 官方操作说明](https://relink.granbluefantasy.jp/cn/manual/detail?p=steam&s=controls) 的偏好 A：LB 格挡，RB 加面键使用能力。另有其他偏好。不能简单把 LB 映射成 RB：这只会重复使用主栏。最终输入需要保留 LB 单按的即时格挡，在 LB 加面键时处理格挡取消、抑制原面键动作并传递按下、持续与松开。当前工具不拦截输入。
- `ability.tbl` 中圣德芬有 16 条记录。前八条对应 `text_limit_bonus.msg` 的 `TXT_LB_NAME_PL2100_ABL_01…08`；09–12 出现在关卡 2736 的预设；13–16 各自复用了以下基础能力的图标、预览和文本键。`text.msg` 的四条 `TXT_ABIF_PL2100_*` 也恰好说明了极彩羽翼下的强化。没有证据表明 13–16 是供玩家自由装备的空槽。

| 能力 | 基础标签尾号 / 动作 / 冷却 | 极彩羽翼候选标签尾号 / 动作 / 冷却 |
| --- | --- | --- |
| 无路可逃 | 02 / 2100 / 25 | 13 / 3100 / 25 |
| 极火虹光 | 05 / 2400 / 80 | 14 / 3400 / 80 |
| 天司之息 | 01 / 2000 / 40 | 15 / 3000 / 50 |
| 定法囚牢 | 08 / 2700 / 120 | 16 / 3700 / 120 |

- `ability_group.tbl` 中圣德芬的 15 条分组只有一条非空，成员正是 13–16。全表 435 条分组仅 9 条非空；其他角色甚至有七成员分组。同一组键还出现在 `skillboard_effect_action_parts.tbl`，经 `skillboard_effect.tbl` 关联到圣德芬的强化效果。因此不应把分组顺序当作面键顺序，也不要靠扩容或重排分组来增加槽位。
- 伊德是更好的天然对照。`TXT_TIPS_BODY_PL1900_02` 明确说龙人化时切换为专属能力。伊德五条分组分别把常态 01、05、07、08、06 与 PL2000 的五项能力关联；另有汇总组。**这不等于可直接给其他角色切换形态**，也不证明能在同一形态中并行冷却。
- [Buff Timer Indicator](https://github.com/Dangoooooo613/GBFR_BuffTimerIndicator) 的 `read_skill_cooldowns` 将四个能力标识和四个读数按槽位配对展示。这是读数方式，不足以推断卸下或变身后计时如何保存。

表结构参考 [GBFRDataTools 2.0.0](https://github.com/Nenkai/GBFRDataTools/releases/tag/2.0.0) 随附的 Headers。`ability.tbl` 和 `ability_group.tbl` 均跳过 8 字节头，记录长度分别为 96 和 56 字节。用 `GBFRDataTools.Hashing.XXHash32Custom.Hash` 交叉核对角色、能力标签及空字符串的哈希。`pl2100_action.msg` 顶层含 66 个同名 `ActionInfo`，必须保留重复键。

## 圣德芬训练场结果

这次变身时常态配装不变，四个槽的动作却全部更换。约 32.6 秒后恢复。下表按读数顺序，不推断面键位置。

| 形态 | 常态配装 | 活动槽标签 | 活动槽动作 |
| --- | --- | --- | --- |
| 常态 | 06 02 01 05 | 06 02 01 05 | 2500 2100 2000 2400 |
| 极彩羽翼 | 06 02 01 05 | 02 05 01 08 | 3100 3400 3000 3700 |
| 还原 | 06 02 01 05 | 06 02 01 05 | 2500 2100 2000 2400 |

极彩羽翼的动作对应表中 13–16，但**活动槽的标签不是 13–16**。例如 02 搭配动作 3100，不能当作常态的 02 / 2100，也不能要求玩家变身后再找「无路可逃」。形态识别必须检查动作，即使常态恰好装备了 02、05、01、08。

另一次测试先使用常态「无路可逃」再变身。第二槽在变身前约剩 21.85 秒，切换后读到 0，约 32.6 秒后回到 21.79 秒并继续递减。该次只记录了配装和槽位冷却，没有同时记录动作。这符合常态冷却被暂停、还原时恢复的表现，不能把中间的 0 当成常态技能已就绪。**未证明两套技能可以同时计时或任意配置。**

## 只读观测

仅用于 Windows 离线训练，先启动 Steam 2.1.1 并进入训练场，选用圣德芬。需要自行准备 [Buff Timer Indicator 源码](https://github.com/Dangoooooo613/GBFR_BuffTimerIndicator/tree/2d3c1ce8302fd475df028fb99a0cbb62213991d8)（保留 `src`、`assets` 和根目录数据），不是 EXE。脚本会导入该源码，使用临时配置，禁用更新、快捷键和模拟数据。已测试 Python 3.13 和 PySide6-Essentials 6.9.3。请自行确认处于离线训练，脚本不会检查联网状态。

```powershell
# 在仓库根目录执行，--reader 指向上述源码根目录
python -m pip install PySide6-Essentials==6.9.3
python -X utf8 research/observe.py --reader 'D:\scratch\GBFR_BuffTimerIndicator' --seconds 180 --sync-preview
# 仅验证解码逻辑，不启动游戏或第三方工具
python -X utf8 -m unittest research.test_observe
```

`dist/observations/` 下 CSV 分列保存常态配装、活动标签、动作、当前槽位冷却。`layout` 表示切换，`gap` 表示数据中断，`zero` 只是读数降到阈值。只接受已知的完整组合。省略 `--sync-preview` 只记录 CSV；开启时另向 `%LOCALAPPDATA%\Relink.DualSkillBar\observed.json` 写入进程号、时间、常态配装与形态，同时只运行一个同步实例。

复测时保持训练场正常冷却，不重置训练。常态使用技能后变身，等形态自然结束，按动作核对变身前后剩余时间。若要测反向继承，在羽翼结束前使用当时可选的技能，记录所在槽与动作，不按常态名指定。

## 可选：加大差异的测试包（非双技能栏）

仅在原版对照后使用。脚本只把 `AB_PL2100_13` 的动作 3100 基础冷却从 25 延长至 55，原版 02 仍为 25。**若 13 不负责运行时冷却，该改动可能完全看不出效果。** 限本机离线训练，不要联机，不要上传 ZIP。

```powershell
# 从自己的 Steam 2.1.1 data.i 提取 system/player/data/pl2100/pl2100_action.msg
# 需要 Python 3.9+ 和 msgpack；输出路径必须不存在
python research/wing_probe.py 'D:\scratch\pl2100_action.msg' 'D:\scratch\WingProbe.zip'
```

关闭游戏，解压 ZIP 到 Reloaded-II 的 Mods 目录，勾选 `Sandalphon - Wing cooldown probe (offline test only)`，确保没有其他 Mod 覆盖同一动作表。通过 Reloaded-II 重新启动，按上述方法复测。结束后退出，取消勾选并重启即可回退。配置和原始文件不由脚本改写。

| 观察 | 解释边界 |
| --- | --- |
| 仅羽翼内起手冷却明显延长 | 变体参数参与计时；仍需检查退出形态后如何继承 |
| 退出时保留更长冷却 | 可见冷却跨形态延续，也可能是引擎复制数值，不证明底层只有一个计时器 |
| 切回能恢复之前尚未结束的冷却，且两边能分别施放 | 支持分别保留状态；还要区分后台推进还是冻结 |
| 没区别 | 先确认包已载入，可能使用基础条目或其他计时机制，不能据此判定共享 |

实战版需要另外证明：能在普通形态下选择第二组、原生施放校验正常、两边冷却随能力而非按键、菜单可读当前角色与可装备列表。以上测试不是这些功能的实现。
