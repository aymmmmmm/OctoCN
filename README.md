# OctoCN 5.6.5 简体中文实验版

适用 Windows x64，Forever 1.60.1.70938 / prod20。以 5.6.4 源码副本为起点。[验收目录](../../outputs/OctoCN-5.6.5-01a2b503/)包含本版发布包、测试回执、差异和还原记录。

## 启动行为

安装、升级、检查与还原都不运行游戏。桌面与游戏目录中的“启动无限”使用同一份程序，安装器也使用同一条启动逻辑。仅在玩家主动点击时打开核对过的 OctoLauncher，参数为空。启动器已经运行时提示使用现有窗口，文件缺失或版本未核实时提示使用官方入口。玩家在 Forever 页面点击 Play。

Launch.cs 不直接调用游戏、连接组件或独立配置。PlayEntry.cs 延续 5.6.4 收据格式，使新版只接管内容仍与收据相符的启动程序和快捷方式。旧版语言配置和玩家文件留在原处。若旧版入口更新失败，应从官方启动器进入。5.6.2 至 5.6.4 的资源清单可识别，旧提示框脚本需要正常升级。

## 提示框与分支

TooltipHost.cs 保留主脚本的混入表、注册、访问器和绘制顺序。词库分成三个数据段和一个规则段，分别附在同一插件内已经核对的原脚本后面，原脚本作为完整字节前缀。词库初始化和逐行翻译单独保护。词库未就绪或翻译报错时继续使用原文，不补造暴雪混入表，不屏蔽游戏错误。

使用相同基础资源构造中文与英文环境下的汉化，兼容回退沿用 LocaleOptions.cs。主脚本与分片需一起重建。目标脚本不符合约定时保留原脚本，旧的可用安装不被不完整候选替换。没有新增必装插件或 DLL。官方 Play 下原始 GetLocale() 的结果由游戏决定。

## 无窗口复核

在配置好开发环境后按下列顺序运行。每个测试只能在有专属所有权标记的临时副本上执行。不要启动发布包进行自动化测试。

- build_offline.py --package 生成 DUAL_LOCALE 程序并执行控制台合约。read-calls565.ps1、lab_static.py 核对发布包。lab_entry565.py、lab_link565.py 验证真实安装包的字节和隔离快捷方式。lab_official565.py 仅读取 Launcher 的资源副本。
- lab_install.py --donor zhCN、lab_install.py --exercise --donor enUS zhCN、lab_install.py --compat-art --donor enUS 按顺序测试。lab_migrate565.py 在同一副本完全还原之后对照 5.6.4 升级和 5.6.5 新装。
- lab_scripts.py、lab_identity565.py、lab_dict565.py、lab_spares565.py、lab_aura.py、lab_141.py 和 lab_141.py --51 核对词库、语法、#141 调用与故障。Lua 5.1 对照只使用临时测试依赖。lab_regression.py、lab_faults.py、lab_upgrade.py、lab_reuse.py 覆盖历史回归。
- lab_maps.py、lab_speed.py、lab_handoff.py 分别核对地图、资源引用和分卷复用。lab_measure.py 对照完整资源与计时。audit565.py 复核回执，lab_finish.tidy 归档备份后验证并清理副本，audit565.py --final 复核清理结果。旧版脚本属于历史资料。

真实登录、#141 和 #121 是否复现、游戏内显示及语言持久性仍需另行实机验收。
