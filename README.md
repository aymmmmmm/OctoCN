# OctoCN 5.6.1 双分支实验版

适配 Forever 1.60.1.70938 prod20，Windows x64。稳定版 [5.5.13 R3](../OctoCN/) 和上一个 [5.6.0 实验版](../OctoCN-5.6/) 保持独立。5.6.1 供封闭验证，常规使用继续保留 R3。

## 功能边界

新安装默认使用 enUS 兼容汉化。选择原生简中实验时，安装器从同一份原始构建分别生成 zhCN 和 enUS，合并写入一次事务。重开工具根据已安装事务恢复模式。语言选择与字体、战网贴图和插件选项分开，沿用原有五行设置文件。

- [双分支构建](DualLocale.cs) 和 [安装事务](Install.cs) 分开生成数据表、ROOT 映射和 TVFS，再合并 Encoding 和分卷。两套语言记录单独回读。共用资源保留各自的文件 ID。
- [数据表检查](Resources.cs) 区分语言位、WDC5 表头和 TVFS 目录。中文保留八张核验过的特殊封装，内部内容待验。兼容路径沿用原表。英文分区附表可能仅由 Encoding 定位，不能强制要求 TVFS 有同名记录。
- [独立语言配置](LocaleOptions.cs) 沿用 5.4 的配置思路。双分支安装后，从当前默认配置生成该事务独立的 zhCN.wtf，缺省只含简中正文及英文语音。不会改默认配置、旧版独立配置或 Launcher。若有原配置，副本可能含个人选项，仅本机保存，请勿上传。该文件不自动接管启动器，不能据此判断游戏 API 返回值。
- [回退流程](Workflow.cs) 沿用原有事务、Guard、缓存与还原。首次手动原生安装失败后，只有确认仍为同一份干净英文基底且没有待恢复事务，才尝试一次兼容安装。升级失败时保留健康版本或通过切换日志恢复。遇到文件归属冲突、正在更新、占用或还原依据损坏时，保留现场。检查和导出不启动游戏。
- [资源差异](Difference.cs) 对损坏的历史对照表跳过统计。可选来源不可用时允许只装内置资源。切换前发现既有中文贴图覆盖会下降时保留原安装，允许重新选择来源或明确取消贴图。
- 运行时仍由官方 Launcher 和客户端决定实际语言。没有改写 GetLocale、启动程序、通信组件或加载 DLL。不能用菜单文字、标签或配置文件证明 API 生效。

## 构建与无界面验证

使用 Windows .NET Framework 64 位编译器、Python 3.12 和 Lua。OCTOCN_INPUT 指向 [锁定开发输入](payload.lock.json) 所在目录，OCTOCN_DATA 指向既有 v5 词库工作区，OCTOCN_R3 指向保留的 R3 仓库，OCTOCN_AUDIT 指向本次独立输出。OCTO_P2、P4、OCTO_P3 分别指向前序离线证据和 P3/P4 开发工具。源码、测试数据与玩家包分开管理。

| 命令 | 作用 |
| --- | --- |
| `python -B build_offline.py` | 编译正式入口和非 TEST 控制台检查，运行后者。加 `--package` 时写入新 ZIP |
| `python -B lab_regression.py` | 只运行恢复、语言、跨阶段、贴图和切换的控制台夹具 |
| `python -B lab_faults.py` 和 `python -B lab_upgrade.py` | 特殊封装、引用损坏、R3 中断升级与恢复 |
| `python -B lab_scripts.py` 和 `python -B lab_maps.py` | 使用已准备的隔离副本，检查脚本、设置模拟矩阵和 5.4 贴图映射 |
| `python -B lab_install.py enUS zhCN --exercise --donor` | 仅限本任务副本。模拟首次失败、旧对照表损坏、提交中断、双分支重试与独立回读 |
| `python -B lab_finish.py --tidy` | 在证据齐全、回滚资料已归档、原件验证通过且没有活动引用时清理本次副本 |

以本目录的 build_offline.py 为构建入口。带 5.6.0 的发布文档、打包脚本和试验包校验器只用于查阅历史版本。禁止把 TEST 或 OFFLINE_LAB 版本作为正常安装器。
