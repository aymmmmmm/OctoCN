# OctoCN 5.6.6 登录助手实验版

基于 5.6.5 发布源文件的新目录。只移植 ForeverLogin 的交互和用户主动填写流程。不会分发或执行微信脚本、BAT 或旧账号库。安装、更新与还原不启动游戏。玩家可以从本版安装器右上角打开助手，官方启动流程保持独立。

## 代码入口

- [Window.cs](Window.cs) 提供安装器入口。[PlayEntry.cs](PlayEntry.cs) 和 [Launch.cs](Launch.cs) 沿用官方启动器交接，只有官方入口已派发或正在运行时才考虑显示可选助手。不会再次启动游戏。
- [LoginWindow.cs](LoginWindow.cs) 处理本机列表、查找、账号编辑和两次明确确认。没有自动提交、批量尝试、账号导入或更新启动组件的逻辑。按键只在玩家主动发起的 45 秒内注册，使用 [RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey)。
- [LoginStore.cs](LoginStore.cs) 通过 [Windows ProtectedData](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.protecteddata.protect?view=netframework-4.8.1) 的 CurrentUser 模式保护本机资料，账号密码另行加密，按账号和游戏路径区分。仅在本次密码确认后解密对应记录，完成或失败后清空临时字符数组。无法防止已控制当前 Windows 用户的程序访问数据。编辑时 .NET 与控件内部的临时字符串无法保证逐份清零。
- [LoginTarget.cs](LoginTarget.cs) 检查选定目录、前台窗口、进程启动时间、客户端尺寸、鼠标位置和该进程的登录状态记录。按字段向指定 Unicode 窗口发送 [WM_CHAR](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-char)，使用 [SendMessageTimeoutW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendmessagetimeoutw) 限时返回。系统消息处理返回成功不能证明游戏已采纳字符。程序不能识别游戏内部的实际焦点，必须由使用者确认。未通过检查时可继续手动登录。

## 构建与复核

使用独立的本地 Windows x64 输出目录。设置 OCTOCN_DATA 为现存的 forever-zhcn-70938/v5，OCTOCN_INPUT 为其 legacy5875/compact52/private/native551，OCTOCN_AUDIT 为新的输出目录。将 TEMP 和 TMP 指向该隔离输出目录。执行 `python -B -X utf8 build_offline.py --package` 后运行 `python -B -X utf8 verify_login.py`。复核脚本还读取同一工作区中已归档的 5.6.5 发布记录和双分支清单。

本版使用 LabLogin、LabOfficial566、LabReuse、LabStandalone 及 LabContract 驱动，测试只运行控制台程序。历史实机数据不充当本版测试结果。[本轮记录](../../outputs/OctoCN-5.6.6-01a2b7eb/离线验收.md)
