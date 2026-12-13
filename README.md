# Relink.DualSkillBar · 圣德芬 LB 副栏实验

**这是 Windows 选技和按键预览工具，不是可施放技能的成品 Mod。** 目标是保留原四槽，另用 LB + X / Y / A / B 直接发动四个能力。不占方向键，不替换普攻、特殊攻击或连段。旧版动作表实验已从当前分支移除，请勿与本工具混用。

This Windows prototype previews four LB chords and saves a secondary Sandalphon loadout. It does **not** cast abilities, alter native slots or consume controller input. The overlay is separate from the game’s own menu. For offline testing only.

## 在能力菜单上测试

1. Windows x64，安装 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)；先启动游戏（推荐无边框窗口），再运行 `DualSkillBar.Preview.exe`。不要把它放进 Reloaded-II 的 Mods 目录。
2. 在游戏「能力」菜单中选择圣德芬的一项能力，等预览视频播放后按 **F8**，约一秒内不要移动光标。F8 只读取一次，不用于战斗切换。按键只在游戏前台检测，但工具不能确认你是否处于菜单。
3. 如果只识别到一个能力，先核对浮层上显示的名称；名称不对就不要点击。如果没有唯一结果，在浮层里手动选一个名称。**用鼠标点 X / Y / A / B 对应的槽**，12 秒未操作则取消。每个槽重复以上步骤。再次给同槽选同一个能力会清空；把已分配的能力选到另一槽会交换两槽。不会写入游戏存档。
4. 在离线训练场按住 **LB** 查看副栏，配合 **X / Y / A / B** 测试选择反馈。只读取 Windows 第一只 XInput 手柄。**游戏仍会收到原始按键**，例如防御、普攻或跳跃；建议在安全处测试。没有接管任何游戏操作、特效、伤害或冷却。右击通知区域图标退出，游戏退出时工具也会关闭。

只想看界面可执行 `DualSkillBar.Preview.exe --demo`。通过下拉框模拟选择能力，点击槽位，再选「模拟战斗输入」测试手柄。预览配置在 `%LOCALAPPDATA%\Relink.DualSkillBar\PL2100.json`，顺序为 X、Y、A、B；模拟模式另存 `demo.json`。仅供本机该角色使用，不区分存档，不检查能力是否解锁。默认不读取原四槽，请手动避免与主栏重复。

### 可选：训练场同步主栏

按[只读观测说明](research/README.md#只读观测)启动 `observe.py --sync-preview` 后，预览工具会读取常态配装。没有自定义配置时，按能力编号从小到大将剩余四项填入 X、Y、A、B，不自动保存。有自定义配置时，重复项标红，不能新分配与主栏重复的能力。识别到极彩羽翼时暂停常态预览，恢复后继续，不用变身技能覆盖配置。

只接收同一游戏进程、1.5 秒内的有效数据。同步中断后回到手动模式，自动补齐、重复检查和变身识别随之停止。上述行为只作用于浮层，不改变游戏输入。

## 技术状态

- Steam 2.1.1 的能力菜单资源中有 `AbilityTop`、`AbilitySelect`、`AbilityChange`，它们是菜单状态名称，不是外部可调用接口。安装的 Mod Manager 2.1.0 公开的是资源及版本接口，未提供能力施放接口。
- `PreviewReader` 查询游戏进程当前占用的 `data/ui/{fhd/,}movie/ab_pl2100_01…08*.bk2` 文件，不读取视频内容。视频可能预加载、缓存或提前关闭，因此这只是选技提示，不是原生光标事件。已用独立进程打开本机预览文件验证识别逻辑，**没有验证实际游戏播放时的文件占用、鼠标交互或实体手柄**。
- `Chords` 只处理新的面键按下，忽略 LB 单按、先按面键再补 LB、RB 同按、多面键冲突和持续按住。不生成键鼠宏。当前没有修改游戏进程或游戏文件。
- 实战还需要接入原生输入分发、角色与菜单状态、装备和解锁检查、施放判定与每项技能自己的冷却。需要验证 LB 原有动作冲突、长按/松开、变身、换角色、换配置后冷却等行为，不能将播放动作当作成功施放。

## 从源码构建和验证

需要 Windows 和 .NET 10 SDK。运行时无需联网。测试不启动游戏。

```powershell
dotnet run --project tests -c Release
# 可选：使用本机游戏的预览文件，测试子进程只读打开文件
dotnet run --project tests -c Release -- 'D:\Games\Granblue Fantasy Relink'
dotnet publish src -c Release -o dist/Preview
.\dist\Preview\DualSkillBar.Preview.exe --demo
```

MIT 仅适用于本仓库原创代码与文档，不含游戏资源或存档。

[四槽与变身能力：数据核对、原版对照与可选冷却实验](research/README.md)
