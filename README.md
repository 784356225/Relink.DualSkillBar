# Relink.DualSkillBar — Sandalphon 4+4 实验

**离线训练场原型 / Offline proof of concept · Steam 2.1.1 (26700131)**

目标是让圣德芬在战斗中使用四个原装技能和四个额外技能。当前版本尝试从地面普攻派生进入未装备的能力动作，**不是第二页 HUD，也不是八个原生装备槽**。已验证文件结构，尚未验证实战。未装备的技能可能无法发动、只有动作无效果，或不计算冷却。仅限离线训练测试，不用于联机。

An experimental data-only mod for Sandalphon. It redirects selected ground combo branches to existing ability actions. It does not implement native slot switching, a second HUD or independent cooldowns. Only the patch format and the resulting action table have been tested. No executable mod code, no save edits, no game files in this repository.

## 两种互斥的测试模式

- **tap（建议先测）**：地面普攻连段中点按特殊攻击。以能力动作代替该段的普通后撤步分支。没有修改起手、普攻连段、长按变身或技能参数。若无反应，检查是否在地面普通形态、是否加载了正确版本。
- **just（保守实验）**：只填四个原本为空的精准特殊攻击派生。普通后撤步不改。引擎未必在这四段检测精准特殊输入，即使 tap 生效，just 也可能无效。

默认在游戏里手动装备 **极火虹光、独守天穹、凛冬暗夜、定法囚牢**（05–08）。下表是预期的四条额外路线，不会自动替你调整装备。

| 地面输入（□=普通攻击、△=特殊攻击） | 尝试发动 | 动作 ID |
| --- | --- | --- |
| □ → △ | 天司之息 / Breath of Life | 2000 |
| □ → □ → △ | 无路可逃 / No Way Out | 2100 |
| □ → □ → □ → △ | 天光轨迹 / Ecliptica | 2200 |
| □ → □ → □ → □ → △ | 一人之力 / The Power of One | 2300 |

前面的 □ 按完美连击节奏推进，尤其第四条需要进入动作 114。tap 是在可派生时点按 △，不要长按；just 则在下一击的完美判定点输入 △。按键以游戏内实际映射为准。未验证天司长形态。

## 从自己的游戏生成测试包

需要 Python 3.9+ 和 [GBFRDataTools 2.0.0](https://github.com/Nenkai/GBFRDataTools/releases/tag/2.0.0)。关闭游戏，在仓库目录运行，替换两个路径：

```powershell
python build.py --index 'D:\Games\Granblue Fantasy Relink\data.i' --tool 'D:\Tools\GBFRDataTools.exe' --mode tap
```

- 输出在 `dist/`，不改写原游戏、存档或 Reloaded-II 配置。已存在同名包时可用 `--out another.zip` 指定新文件。
- `--mode just` 生成另一种测试包。两种模式共用一个 Mod ID，**不要同时安装**。
- `--extra 3 2 1 4` 可以按顺序重排四条派生；也可从 1–8 任选四个不同编号（05 极火虹光、06 独守天穹、07 凛冬暗夜、08 定法囚牢）。手动装备剩下四个。不同技能对动作环境有不同要求，尤其反击和多段技。
- 已有原版 `pl2100_action.msg` 时，可用 `python build.py --table PATH --mode tap`，无需再提取。

## 安装与回退

1. 安装 [Reloaded-II](https://github.com/Reloaded-Project/Reloaded-II/releases)、[Granblue Fantasy Relink Mod Manager](https://github.com/WistfulHopes/gbfrelink.utility.manager/releases/tag/2.1.0) 和 Reloaded File Redirector。
2. 解压一个 ZIP 到 Reloaded-II 的 `Mods` 目录，确认 `Mods\gbfrelink.dualskillbar.sandalphon\ModConfig.json` 存在。
3. 在对应游戏下勾选 `Sandalphon 4+4`，通过 Reloaded-II 启动。排除其他替换 `system/player/data/pl2100/pl2100_action.msg` 的 Mod。完美连击提前判定 Mod 改的是不同文件，但会改变输入时机，建议先单独测试。
4. 回退只需取消勾选并重启。更换模式前退出游戏，替换同一 Mod 目录，勿叠加。

## 训练场验收

1. **先测第二条**：未装备无路可逃时，面对稍远的木桩输入两次普攻再点特殊攻击。记录是否突进、是否造成命中。若仍然只是后撤步，先检查日志与输入节奏。
2. 若无效，将无路可逃改成已装备技能后重试作为对照。能播放动作不等于完整施放。
3. 对每条路线记录首次效果、立刻复用能否生效、等待冷却后的行为，以及原四槽是否被消耗。若绕过冷却或影响其他槽，停止实战使用。不要用无限冷却设置做测试。
4. 记录切换形态、重进训练场、停用 Mod 后的结果。未通过这些检查前不能认为八技能已实现。

## 验证与许可

`python -m unittest -v` 运行合成数据测试。另可安装 `msgpack`，设置环境变量 `RELINK_ACTION_TABLE` 指向本机原始动作表后重跑，独立解码两种生成结果并逐字段比对所有 66 个动作。该表重复使用 `ActionInfo` 作为键，不能按普通字典反序列化。构建器校验原表 SHA-256，保留记录顺序和非目标字节；其他版本默认拒绝生成。

MIT 仅适用于本仓库的原创代码和文档。请勿提交游戏数据、生成的 ZIP 或存档。技能编号与名称参考 [Buff Timer Indicator](https://github.com/Dangoooooo613/GBFR_BuffTimerIndicator)；派生方案受到 [Complete character - Gran and Djeeta](https://www.nexusmods.com/granbluefantasyrelink/mods/811) 的启发。未使用其他 Mod 的游戏文件。
