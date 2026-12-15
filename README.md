# Relink.DualSkillBar · 通用双技能栏

0.7.1 离线预览版（Steam 2.1.1）。每名角色新增四个副技能槽，使用游戏原生能力菜单和战斗技能栏。

## 安装和操作

1. 需要 Windows x64、对应 Steam 2.1.1 游戏文件、Reloaded-II 与 Reloaded.SharedLib.Hooks。先停用其他版本的双技能栏插件。
2. 将 ZIP 内的 `gbfrelink.dualskillbar.universal` 文件夹解压到 Reloaded-II 的 `Mods` 目录，在 Relink 配置中启用 Dual Skill Bar。只包含 DLL 和 ModConfig.json，无需自行构建。仅供离线使用。
3. 主栏仍由游戏原生能力菜单管理，按原版规则选技、换位、移除和保存。副栏在能力四槽页按 **F / R3** 切换，保留角色名旁的页标记、菱形图标和底部提示。首次默认四格空，不自动分配。只能选择该角色已学且不在主栏的技能；选到副栏已有技能时会换位。
4. 战斗中按住当前绑定的**格挡键**再按技能键。默认手柄 LB + X/Y/B/A（左/上/右/下），键盘 Q + 1～4。单按格挡仍是防御，显式主栏键优先。按住格挡时复用原生技能栏展示副栏和冷却。
5. 主栏或变身当前栏占用的同名技能会在副栏暂时隐藏，不会删掉其他格的配置。切换角色、改配或进入能力菜单会取消尚未发出的请求。每名角色独立保存，不区分同一账户下的存档；每次选择和发动前会复核学习状态。

配置在 `%LOCALAPPDATA%\Relink.DualSkillBar\profiles\<角色哈希>.json`，按左/上/右/下存原生标签。没有对应角色的配置时从空栏开始。损坏的配置不会被自动覆盖；诊断日志为同级根目录下的 `universal.log`。禁用插件即可停止加载，不会用副栏覆盖原生主栏或写入游戏存档。

副栏冷却按技能基础时长和充能数独立计算，确认施放后开始计时，不保证同步游戏内的减冷却效果。不同角色的变身换技与冷却显示尚未逐一实机验证。

## 项目结构

`src/DualSkillBar.csproj` 是唯一的 Mod 项目，`src/Mod.cs` 负责加载、版本校验和初始化。

| 目录 | 职责 |
| --- | --- |
| `src/Input` | 按键映射、组合键识别和输入过滤 |
| `src/Combat` | 角色状态、技能请求与确认、独立冷却 |
| `src/Hud` | 战斗技能栏、冷却进度和就绪提示 |
| `src/Menu` | 能力菜单、选技列表、页面标记和按键提示 |
| `src/Configuration` | 四槽配置、有效性检查和按角色读写 |
| `src/Interop` | 游戏内存读取、角色与动作表解析 |
| `tools` | 发布包构建脚本 |

## 构建与打包

需要支持 .NET 9 的 SDK 和上述 Reloaded-II 依赖。默认安装目录为 `D:\Reloaded-II`，可通过环境变量 `ReloadedDir` 指定其他路径。在仓库根目录执行：

```powershell
# 仅编译
dotnet build src -c Release

# 编译并打包（需要 Python 3）
python tools/package.py
```

默认输出到 `dist/`，也可将输出目录作为脚本的第一个参数。ZIP 仅包含 Mod 目录下的 `DualSkillBar.Universal.dll` 和 `ModConfig.json`。
