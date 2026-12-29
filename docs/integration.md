# 5.7.0 仓库整合记录

2026-12-29，以 GitHub 的 [3a35f58](https://github.com/aymmmmmm/OctoCN/commit/3a35f58bb99e8d8b4e4f560df7388c03e43d6b22) 为基线。版本仍为 5.7.0 一体化实验版。原有 47 个生产 C# 文件、3 个 Lua 文件、6 张图片、清单、资源锁和别名数据按原始字节核对。构建仍按原文件名排序计算标识。

## 旧版功能和修复

| 来源 | 保留内容与演进 | 实现和复核位置 |
|---|---|---|
| 5.5.12.2 及以前 | 同构建手动重装、旧版记录、外置字体、索引和分卷校验、跨阶段还原 | [Guard](../src/Installer/Guard557.cs)、[还原](../src/Installer/RestoreGuard.cs)、[字体](../src/Localization/Fonts558.cs)、[发布条件](../tests/csharp/LabContract.cs) |
| 5.5.13 R2/R3 | 先验证升级快照再发布活动记录，保留主动还原意图和未知文件，原安装可用时恢复中断 | [升级日志](../src/Installer/SwitchJournal.cs)、[替换](../src/Installer/Replacement.cs)、[R2](../tests/csharp/R2Cases.cs)、[R3](../tests/csharp/R3Cases.cs) |
| 5.6.0 | 动态脚本锚点、词条、原生中文分支、特殊表封装和地图引用核验 | [脚本](../src/Localization/ScriptAnchors.cs)、[资源回读](../src/Core/NativeReadback.cs)、[故障用例](../tests/csharp/LabFaults.cs) |
| 5.6.1–5.6.2 | 两套语言各自回读，按事务识别旧安装，部分下载、文件占用和别名表检查 | [双分支](../src/Localization/DualLocale.cs)、[引用扫描](../src/Core/AliasScan.cs)、[复用测试](../tests/csharp/LabReuse.cs) |
| 5.6.3–5.6.4 | 自动选择语言、失败时的受限兼容回退、桌面入口归属及原脚本降级 | [语言策略](../src/Localization/LocaleOptions.cs)、[入口](../src/Launcher/PlayEntry.cs)、[入口回归](../tests/csharp/LabStandalone.cs) |
| 5.6.5 | 词库分片、宿主加载失败时保留原文与原操作对象 | [分片](../src/Localization/TooltipHost.cs)、[词库对照](../tests/lua/Dictionary565.lua)、[模拟宿主](../tests/lua/host_cases.lua) |
| 5.6.6–5.6.7 | 官方启动和回退、保留配音、旧登录记录与用户确认、校准和窗口目标复核 | [启动](../src/Launcher/ForeverLaunch.cs)、[偏好](../src/Launcher/ClientTextPreference.cs)、[账号往返](../tools/verify_accounts.py)、[启动复核](../tests/csharp/LabForever567.cs) |
| 5.7.0 | 多客户端、桌面账号管理、汉化管理、设置、帮助及诊断导出 | [统一桌面](../src/UI/Desktop.cs)、[任务](../src/UI/TaskRunner.cs)、[交互回归](../tests/csharp/LabUnified.cs) |

R3 的 29 个本机变更条目逐项比对过。升级日志、替换、字体和翻译模板在忽略换行后相同。新版本的安装与归属校验已经识别语言分支，界面职责也分散到 Hub、Session 和 TaskRunner。保留这些新实现。R2 的窗口断言改用统一界面状态，实际控件和异步行为仍须在 Windows 核验。

早期试验使用过独立语言配置、显式切换和旧窗口。当前版本沿用 5.7.0 的自动选择、官方启动与桌面交互，不重新启用已退役的实验路径。5.7.0 交付范围不含游戏内账号面板。这里记录的是源码与测试覆盖，不能据此认定每个旧版行为已在实机重现。

## 兼容输入和版本管理

- [锁定清单](../tests/fixtures/baseline.json)只保留构建校验值和合成清单摘要。5.6.6 与 5.6.7 的账号存储实现校验值相同，仅保留一份[只供测试的实现](../tests/fixtures/LoginStore567.cs)，用虚构账号验证旧写、新改、双向回读。生产编译不扫描 tests。
- 完整回归可直接读取原有 outputs.zip 中指定的两份 5.6.5 测试清单。旧版源码目录、5.6.7 整份验收目录不再是必需输入。原始私有词库和旧包不随仓库分发。
- 本地历史标签为 `archive/5.5.12.2`、`archive/5.5.13-R3`、`archive/5.6.0` 至 `archive/5.6.7` 和 `archive/5.7.0`。R3 和 5.6.0 至 5.6.6 为本次导入的源码快照，其他标签指向既有 Git 提交。8 份新导入快照共 743 个文件条目，已逐一比对原件。标签未推送，旧目录原件保留。
- 历史程序在原始提交的 releases 路径中。本机 5.7.0 的原始安装包和校验值移入忽略目录 `dist/5.7.0/`，未重签或替换。以后只修改当前源码，发布时另建版本标签并通过 GitHub Releases 分发。本次未发布。

## 本机验证和边界

从 Git 暂存区单独检出 119 个文件，未挂接相邻版本目录。复核使用外部只读的词库和历史测试输入。在 macOS arm64 上使用临时的 .NET 8、Roslyn 4.11、.NET Framework 4.8 引用程序集和 Lua 5.4.7。交叉编译 Windows x64 主程序及 14 个测试构建，发布目标不含测试代码。部分测试条件编译会产生未赋值字段警告。另以 AnyCPU 编译纯数据驱动，读取锁定载荷并生成离线 Lua 测试输入。

| 已实际运行 | 结果 |
|---|---|
| 生产输入和历史清单 | 59 项生产输入，2 份旧版模拟清单，载荷、别名和翻译规则摘要核对 |
| 数据解析 | 252 张表、227,193 条翻译、45 份界面脚本 |
| 提示框与动态模板 | 46 项提示、3,793 个模板、3 个编译负例 |
| 显示与语言 | 插件兼容开关各 4,010 项，576 组模拟矩阵，192 组语言状态 |
| 宿主与词库 | 14 组模拟宿主，113,701 次词条查询对照 |

Windows 的完整打包、故障注入、安装升级、还原、账号往返、真实窗口和游戏内语言仍待验证。下一步按[构建与测试](build.md)运行完整 Windows 回归，再在 70938 隔离副本进行实机验收。旧版[实机记录](milestone-5.6.7.md)和[5.7.0 原版验收](5.7.0.md)单独保留。
