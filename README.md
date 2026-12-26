# OctoCN

OctoWoW Forever 简体中文补丁，当前版本为 **5.5.12 测试版**，适用于 Windows x64。游戏仍通过官方启动器的 Play 进入。工具不直接启动游戏，不修改启动器、连接组件或 Config.wtf。

> 仅供受控测试。若英文版刚经官方修复恢复，先保留备份，暂勿叠装。详见[本版说明](docs/5.5.12.md)。

[下载 5.5.12 Windows x64 测试版](https://github.com/aymmmmmm/OctoCN/raw/main/releases/5.5.12/OctoCN-5.5.12-Guard-x64.exe) · [SHA-256 校验值](releases/5.5.12/SHA256.txt)

## 安装与还原

1. 退出游戏和启动器，运行下载的 EXE，选择含 `Data` 和 `_forever_` 的游戏根目录。
2. 若检测到 5.4 或 5.5.0 至 5.5.11（含 Guard） 的旧安装记录，先点「还原英文」。保留备份目录，避免叠装。
3. 默认优先沿用玩家中文字体，并开启插件简中兼容。按需选择字体策略和插件设置后点「检查文件」，通过后安装简体中文。默认保留原版贴图，勾选可选项后才从战网目录读取符合条件的中文贴图。
4. 关闭工具，从官方启动器点击 Play。若只需要部分中文名称提示，可在未安装原生补丁时选择「仅装提示」。

## 跨阶段更新

大版本更新前建议先还原英文。若启动器已升级，等更新完成并退出启动器，再检查文件。构建、索引和分卷一致时可按新版重新合入。

- 重装中断时，第一次「还原英文」只撤回未完成的操作。若还有旧记录，请再次检查。
- 发现下载残留、混合索引或旧分卷仍被引用时，工具会停止。请先完成官方更新及校验，避免手工复制旧索引。
- 新增或改写的内容可能保留英文。差异报告位于游戏目录下的 `OctoCN-Community5512/backups/<事务编号>/changes.txt`。
- 第三方插件仍可能按 enUS 选择语言。未来阶段的构建格式和启动器规则需要重新验证。

## 开发与离线回归

需要 Git 完整历史、可从命令行运行的 Lua、Windows x64、Python 3.12 和 .NET Framework 4.x 的 64 位 C# 编译器。脚本仅使用 Python 标准库。

`releases/5.5.12/` 包含已验收的测试程序和校验值。从源码构建需另备私有输入，包括 `OctoCN-5.5.1-PlayerTest.zip`，将它放入仓库的 `private/` 目录，或将环境变量 `OCTOCN_INPUT` 指向存放该文件的目录。脚本按 [payload.lock.json](payload.lock.json) 校验压缩包、程序和载荷，只提取数据，不执行旧版程序。

私有数据根目录默认为 `private/v5`，可用 `OCTOCN_DATA` 指定。需要 `legacy5875/pre52/private/` 中的 `天赋关联.csv` 和 `战斗说明比对.csv`。还需要 `legacy5875/revision511/private/baseline/5613055.z` 和 `replies/private/天赋名称核对.csv`。

```powershell
python -X utf8 -B build_offline.py --check
python -X utf8 -B build_offline.py
```

第一条运行完整离线回归。第二条通过相同回归后在 `dist/` 生成测试包，不覆盖已存在的同名 ZIP。每次运行的 JSON 报告也保存在该目录。

## 代码导航

| 模块 | 作用 |
| --- | --- |
| Display5512.lua、Tooltip556.lua | 插件语言兼容、任务及聊天文字、动态提示 |
| Fonts558.cs、Guard557.cs | 字体策略、原版记录及暂存分卷核对 |
| Window.cs、Install.cs | 界面、安装事务、回读和还原 |
| RestoreGuard.cs、Updates.cs、Difference.cs | 还原核验、更新检查、文件归属、跨版本差异 |
| DynamicPatchers.cs、Schema.cs | 按行合入译文、识别移动的文本列 |
| CascEngine.cs、CascBuilders.cs、Resources.cs | 资源读写、索引构建、英文分支引用和内容校验 |
| Phases.cs、Recovery.cs、TextureCases.cs | 合成升级、故障恢复和贴图边界测试 |

详见 [版本历史](CHANGELOG.md) 和 [5.5.12 使用与验收说明](docs/5.5.12.md)。
