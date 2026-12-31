# OctoCN 5.7.1 汉化预览版

适用于 Windows x64 和 OctoWoW Forever 1.60.1.70938 prod20。这个版本把登录助手、汉化管理、设置和使用说明整合在同一个 Windows Forms 程序里。详见[玩家使用说明](使用说明-5.7.1.txt)。

## 开始使用

1. 在左下角选择含 `Data` 和 `_forever_` 的本地客户端根目录，完整路径最多 112 个字符。首次安装或升级前，等待官方更新完成，退出游戏和启动器。在「汉化管理」中安装或升级中文。安装完成后不会自动进入游戏。
2. 已安装 5.6.6 或 5.6.7 双分支资源时，可先用 5.7.1 程序试启动。原桌面快捷方式仍可能指向旧版。要更新入口，请在新版中完成升级。
3. 在「登录游戏」选择「手动登录」，也可以选一个账号后点「启动无限」。需要回退时按提示使用官方 Launcher。结果不明确时先检查游戏是否已启动，避免重复打开。
4. 登录角色后输入 `/run print(GetLocale())`。退出游戏并从同一入口再次验证。配置中出现 `zhCN` 只说明文件回读结果。

## 账号与密码

- 本版在桌面程序管理账号。可分组、搜索、置顶和拖动排序。默认使用逐项确认的辅助填写。预览版可按客户端开启「双击快捷登录」。详见[玩家图文指南](玩家图文指南.md)。
- 在「添加账号」或「编辑」中勾选「在本机加密保存密码」，可在同一 Windows 用户和同一客户端目录下跨次使用。5.6.6、5.6.7 与本版共享账号记录，编辑和删除会影响旧版。未勾选时，新输入的密码仅本次可用，切换客户端或退出程序后清除。
- 首次辅助填写要先校准。点账号框中央按 F8，再点密码框中央按 F9。校准只记录位置。实际填写前先清空两栏，再分别确认。密码输入前务必检查光标所在的输入框，位置校准无法确认游戏内部焦点。不确定时直接手动登录。

## 入口和职责

- Desktop.cs、Input.cs 和 LoginWindow.cs 负责窗口、用户输入、后台任务和可取消的逐项确认。Draw.cs、Pages.cs、AccountsView.cs、Guide.cs 沿用带说明原型的绘制和命中布局。窗口没有 WebView 依赖。
- Hub.cs 和 Session.cs 管理页签、客户端上下文、筛选、账号和选项。Profiles.cs 按客户端保存配置与两种语言的校准。LoginStore.cs 使用旧账号库格式和当前 Windows 用户的 DPAPI。会话密码只保留受保护的内存副本，不写入账号库。
- LoginTarget.cs 在每次确认时核对游戏路径、进程、启动时间、前台主窗口、登录状态、尺寸及位置。辅助填写时，用户仍需检查密码框并手动提交。
- QuickLogin.cs 和 QuickTarget.cs 只响应本客户端明确开启后的账号双击。程序核对路径、进程号、启动时间、窗口、登录代次和前台状态，用 Windows UI Automation 定位可写的账号框、受保护密码框及唯一登录按钮。不读取密码框内容、不发送全局按键、不确认弹窗。已部分填写或提交结果不明时停止，不重试。
- TaskRunner.cs 将操作接到原有安装、检查、修复、还原、启动和诊断。快速状态与完整检查分开。PlayEntry.cs 以回执管理完整的一体化入口和快捷方式，保留不属于本次安装的文件。
- ForeverLaunch.cs 和 ClientTextPreference.cs 沿用 5.6.7。Language.cs 兼容 5.7.0 旧记录并生成 5.7.1 记录。启动依赖可验证的双分支安装记录，配置回读不能代替游戏内 GetLocale()。
- 使用原有汉化资源、动态表、脚本、字体、索引保护与事务恢复。贴图来源不可用与明确关闭贴图分别处理。不要混用旧版活动记录和其他事务的备份。

## 从仓库根目录构建

安装器针对 Windows x64 的 70938 prod20，使用完整 .NET Framework 4.8 的 64 位编译器和 WPF 目录内的 WindowsBase、UIAutomationClient、UIAutomationTypes 引用。完整构建使用 Python 3.12 或更新版本，回归还需 PATH 中的 Lua 5.4。先检查 `python -B octocn.py --help`。构建使用 [src](../src/) 下的生产代码，按文件名排序生成版本标识。测试驱动、兼容样本和输出目录都不参与生产编译。

| 环境变量 | 输入 |
|---|---|
| `OCTOCN_INPUT` | [payload.lock.json](../data/payload.lock.json) 指定的旧包所在目录 |
| `OCTOCN_DATA` | v5 资源目录，含词库、模板基线与天赋名称核对文件 |
| `OCTOCN_HISTORY` | 完整回归用的历史 outputs.zip，只读两个已锁定摘要的模拟清单 |
| `OCTOCN_ARCHIVE_565` | 已有这两个模拟清单的目录，可替代上面的 ZIP |
| `OCTOCN_ARCHIVE_567` | 可选，传入原始验收目录时额外逐字节比较旧包载荷 |
| `OCTOCN_FEED_ARCHIVE` | 可选，提供组件摘要归档时额外检查引用 |

本次移动盘布局可在 PowerShell 中从仓库根目录解析本地输入。先核实当前目标版本和可用目录。

```powershell
$env:OCTOCN_DATA = (Resolve-Path -LiteralPath '../forever-zhcn-70938/v5').Path
$env:OCTOCN_INPUT = Join-Path $env:OCTOCN_DATA 'legacy5875/compact52/private/native551'
$env:OCTOCN_HISTORY = (Resolve-Path -LiteralPath '../../outputs.zip').Path
python -B octocn.py check --baseline --resources
```

| 命令 | 范围 |
|---|---|
| `python -B octocn.py check` | 无客户端、无需私有输入，核对源码、测试入口和文档链接 |
| `python -B octocn.py check --baseline` | 以原版 59 项输入和预览版差异清单核对全部 66 项生产输入 |
| `python -B octocn.py check --resources` | 增加私有输入、语言规则、旧包载荷和双分支模拟清单检查 |
| `python -B octocn.py build` | 编译并检查发布条件，不保留安装包 |
| `python -B octocn.py build --package` | 在本机生成预览 EXE 和含图文说明、文本说明及校验值的 ZIP，不发布 |
| `python -B octocn.py recovery` | 在合成目录测试 R2、R3 与原生资源异常 |
| `python -B octocn.py verify` | 语言、账号跨版、故障恢复、打包、桌面交互和启动模拟全套回归 |

后三种子命令在 Windows 上使用独立输出目录。可传 `--out` 指向一个尚不存在的短路径，否则在 `artifacts/` 下创建。避免路径过长导致合成客户端根目录超过 112 个字符。每个测试进程只清理带本次标记的临时目录，验收回执和安装包保留在输出目录。完整回归以最后生成的 `verified.json` 为准。

## 5.7.1 预览版验收

- [原版清单](../tests/fixtures/baseline.json)保留原始 5.7.0。新增的[差异清单](../tests/fixtures/quick-login.json)覆盖账号、启动和窗口代码，[汉化修订清单](../tests/fixtures/localization570.json)单独锁定汉化输入、原生修订和动态规则。[安装兼容性清单](../tests/fixtures/compat570.json)覆盖预览版 3 的安装、诊断和桌面入口。[CASC 差异清单](../tests/fixtures/casc570.json)和[发布清单](../tests/fixtures/release571.json)分别记录三阶段优化和 5.7.1 版本字段。打包前用 `python -B docs/guide/render.py --check` 检查离线版。如改过图文指南，先去掉 `--check` 重新生成。
- Windows 隔离客户端使用测试账号。测试两个目录各自的开关、相同账号名、分组筛选和换号。先启动和已启动都要核对正确的游戏窗口。普通启动、取消、密码不可用、同目录多开、失焦、窗口重建、登录页变化与已有不同账号都不应自动提交。
- 先确认目标客户端是否向 Windows 公开可写的账号框、受保护密码框和登录按钮。条件齐全才验证一次提交，未提供控件时核验 F8/F9 辅助，识别到歧义时要求手动核对。检查诊断中没有账号与密码。真实客户端验收通过前不要将模拟结果当作游戏登录成功。

不要将旧版源码目录配置为输入。旧账号文件读写实现只用于隔离的合成账号测试。客户端安装、还原、真实登录和两次 `GetLocale()` 仍需在 Windows 隔离客户端另验。
