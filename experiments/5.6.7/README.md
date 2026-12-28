# OctoCN 5.6.7 双分支中文启动实验版

本版由 5.6.6 的独立源码副本构建。启动行为参考用户提供的 ForeverLogin 原版、V2.2 中的启动和语言偏好功能。发布包不含第三方程序、脚本、账号、校准和个人配置。

## 入口与边界

- [LoginWindow.cs](LoginWindow.cs) 的「启动无限」、[Window.cs](Window.cs) 的启动按钮和本版生成的 [桌面入口](PlayEntry.cs) 都使用同一个 play 操作。安装、检查与还原不会启动游戏。已装 5.6.6 双分支时可先在新版助手里测试，旧快捷方式只有更新后才切换到本版。
- [ForeverLaunch.cs](ForeverLaunch.cs) 使用现有双分支清单和构建归属校验，核对已知 70938 prod20 组件，使用官方启动请求。只在正常返回并核对到本目录游戏时才处理本地文本偏好。组件拒绝或更新时由 [Launch.cs](Launch.cs) 保留官方入口。游戏已运行、超时和结果不明时不重复发起启动。
- [ClientTextPreference.cs](ClientTextPreference.cs) 只处理当前默认配置里的 textLocale。保留其他行、配音、编码字节及换行。临时文件替换前若检测到其他设置改动则放弃。不会加载 5.4 的旧独立配置或改动启动组件。读回结果记录在汉化器目录 last-launch-567.txt。文件成功与游戏 API 验收分开。
- [LoginStore.cs](LoginStore.cs) 和 [LoginTarget.cs](LoginTarget.cs) 与 5.6.6 一致，本机记录按 Windows 用户和游戏目录区分，逐项确认后辅助输入，由玩家最终提交。

## 复核

在 Windows x64 下给 OCTOCN_AUDIT 设置独立的新输出目录，并将 TEMP 及 TMP 指向该目录。OCTOCN_DATA 指向现有 forever-zhcn-70938/v5，OCTOCN_INPUT 指向其 legacy5875/compact52/private/native551。在本目录执行 `python -B -X utf8 build_offline.py --package` 和 `python -B -X utf8 verify_login.py`。验收依赖工作区中 5.6.5 的双分支清单、5.6.6 发布记录及历史发布包。校验只调用无界面测试驱动，不启动发行程序或真实游戏。

测试资料与归档按本地目录配置。可用 `OCTOCN_ARCHIVE_565` 和 `OCTOCN_ARCHIVE_566` 明确指定两个历史版本的验收目录。有基线清单时，可用 `OCTOCN_SOURCE_566` 指定旧版源码目录。`OCTOCN_FEED_ARCHIVE` 指向可选的组件摘要归档。旧版载荷、内部资料和真实客户端不随源码提供。

[使用说明](使用说明-5.6.7.txt)　[实机里程碑与验收范围](MILESTONE.md)
