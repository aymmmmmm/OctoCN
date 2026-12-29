# OctoCN 5.6.0 原生简中实验版

目标客户端为《无限》Forever 1.60.1.70938 prod20，Windows x64。项目从独立保留的 [5.5.13 R3](../OctoCN/) 工作目录复制而来。R3 包与源码保持原位。当前实验仅覆盖离线资源与事务，玩家继续使用 R3。

| 产物 | 使用方式 | 作用范围 |
| --- | --- | --- |
| [原生简中离线审计包](dist/5.6.0-Experimental/OctoCN-5.6.0-Experimental-zhCN-Offline-x64.zip) | [实验说明](LAB-5.6.0.md) | 只接收 121 份原件摘要完全匹配的专属副本。构建双分支、往返、回读、还原后清理 |
| [兼容模式实验包](dist/5.6.0-Experimental/OctoCN-5.6.0-Experimental-Compat-x64.zip) | [封闭测试说明](TESTING-5.6.0.md) | 原有 enUS 兼容路径。无实验切换入口。需由 5.6 处理其生成的事务 |

## 实现范围

- **P0** 修复脚本锚点误报、装备外观热更、击杀计数、物品词缀链接、宿主降级统计。复核 18 条样本缺口。保留原文本、ID、交互对象和战斗时序约束。相关实现见 [脚本定位](ScriptAnchors.cs)、[函数位置](ScriptScopes.cs)、[动态合入](DynamicPatchers.cs)、[显示逻辑](Display5512.lua) 与 [复核词条](Reviewed560.lua)。
- **P1** 独立记录原版、词库参考与输出语言。统一处理 ROOT 语言掩码、顶层虚拟路径、WDC5 语言字段、原版标签和回读。发布标识绑定载荷、规则及代码。可重建的合入结果分语言缓存，原始分卷摘要按文件身份和变更记录验证。旧事务按英文基底读取，官方更新和还原沿用 Guard 及原事务机制。见 [语言](Language.cs)、[缓存](Incremental.cs)、[状态](Workflow.cs)、[还原](RestoreGuard.cs)、[事务](Install.cs)。
- **P2** 用当前构建的 ROOT、TVFS 和 Encoding 重选中文分支，原样保留可核验的原版资源。按当前 ID 回填定制地图、模型、贴图与其他引用。8 张含不支持数据块的表保留原始中文封装，并单独报告。禁止据此认定内部内容或实机读取通过。见 [表和语言组件](NativeTables.cs)、[原件补齐](NativeAssets.cs)、[ROOT 分组](NativeRoot.cs)、[资源匹配](NativeProjection.cs)、[逐项读回](NativeReadback.cs)。

实验代码仅在 TEST 和 OFFLINE_LAB 同时定义时启用。独立程序再使用 SEALED_LAB 入口。游戏内 GetLocale()、文本与语音实际加载、通过官方 Play 重启两次、角色登录、地图、插件、战斗及实际更新仍待验。未提供修改启动器、写入 Config.wtf、替换 GetLocale() 或自动重试的方法。

## 从源码复现

在本目录操作。需要系统 .NET Framework 64 位编译器、Python 3.12 以上、Lua 和本机已有开发输入。不会把原始客户端、可选资源、玩家缓存、私有 CSV 或原始补丁包纳入源码。

1. 环境变量 OCTOCN_R3 指向保留的 R3 仓库。历史回归只读取 Git 对象。R3 升级回归核对工作目录对应的发布记录。
2. OCTOCN_INPUT 指向包含 OctoCN-5.5.1-PlayerTest.zip 的目录。[锁定摘要](payload.lock.json)标识共用的基础词库，构建过程只读数据段。
3. OCTOCN_DATA 指向 v5，需有 legacy5875/pre52/private 下的天赋关联.csv、战斗说明比对.csv，legacy5875/revision511/private/baseline/5613055.z 和 replies/private/天赋名称核对.csv。独立字段分析还会从 v5 的父级加载本项目的离线读表工具。
4. OCTOCN_AUDIT 设为专用的外部审计目录，保留运行记录。默认写到 dist/lab。物理副本需要临时盘至少预留约 90 GiB。

~~~powershell
python -X utf8 -B build_offline.py --packages
python -X utf8 -B build_offline.py --locale
python -X utf8 -B build_offline.py --check
python -X utf8 -B lab_upgrade.py
~~~

--packages 做编译、程序集依赖、入口隔离和打包自检。--locale 单跑语言与事务用例。--check 全量合成回归，不发布程序。无参数执行 build_offline.py 跑完全部回归后生成两套独立压缩包，拒绝覆盖已有交付文件。code-review 记录包含源码摘要、测试明细与临时目录状态。

## 物理副本

用 [随包驱动](lab_runner.py) 可一次完成独立构建、回读、还原及清理。开发环境另有 [深度审计驱动](lab_audit.py)，用于单独检查分支、热更脚本、缓存回放、阶段迁移与故障恢复。任何写入测试须在带本轮归属标记的临时目录执行。所有原版元数据来自同一套经过核对的文件。模拟原版中文标签的场景只用于还原测试。

下例仅适用于有对应 5.5.6 活动记录、本机可选资源和五份回放输入的开发环境。普通的原版副本省略 --legacy-556。没有对应美术目录时省略 --art。缺少实际回放输入时省略 --samples，此时不执行缓存回放和独立字段审计。运行期间不要启动第二个写入同一副本的任务。

~~~powershell
python -X utf8 -B lab_audit.py --client "E:\OctoWoW Forever" --art "E:\World of Warcraft" --samples --legacy-556 --output "E:\Octo56-audit"
python -X utf8 -B lab_audit.py --summary --output "E:\Octo56-audit"
~~~

复现回放时只将五个固定缓存或热更日志文件复制到隔离目录。可信开发输入还包括 v5 上级目录的 70938-layouts.json、wdc70938.py 和 v5 下原有的 builder/session_evidence.py、legacy5875/audit509/replay_all.py、next/quest_notes.py。安装包无需这些开发文件。

| 用例 | 实际范围 |
| --- | --- |
| [语言与事务](LocaleCases.cs) | 标签、不同语言目录编号、校验与缓存错放、旧事务保护 |
| [脚本和状态矩阵](lab_scripts.py) | 45 个基线、177 个修改片段、插件开关、模拟控件与动态提示。矩阵只测逻辑，未渲染像素 |
| [原件清点](lab_inventory.py) | 两语言 ROOT、虚拟目录、完整本地编码、共用数据表 |
| [异常输入](LabFaults.cs) | 原始封装、引用清单和三组动态编号 |
| [独立对比](lab_review.py) | 两条分支的表、字段、占位符、脚本和缓存回放 |
| [R3 内容对比](lab_compare.py) | 同一基底及样本上逐项比较 R3 与 5.6 兼容版的资源字节摘要、内容键、编码键和显示字符串 |
| [安装往返](lab_install.py) | 真实分卷副本、故障注入、模拟中文基底、可选中文资源 |
| [旧事务](lab_legacy.py)及 [R3 升级](lab_upgrade.py) | 5.5.6 原始部署文件与备份的隔离还原，R3 源码生成的合成事务升级、中断和重试 |

这次交付逐项执行了这些测试，开发入口的 --summary 只读取审计记录。各次结果以实际收据为准。

构建完成后可用 `python -X utf8 -B lab_verify.py` 独立核对交付包。若有开发前保存的 R3 清单，可用 `--baseline` 指定该 JSON，另外核对 R3 文件、提交和原有工作区状态。

先看 [5.6 变更](CHANGELOG.md)，[旧版说明](docs/5.5.13-R3.md)仅供历史对照。
