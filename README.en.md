# OctoCN 5.7.1

[简体中文](README.md) · **English**

OctoCN adds Simplified Chinese text to OctoWoW Forever. You can manage accounts and launch the game from the same desktop app. Installing the localization leaves the game closed until you choose to start it.

## 5.7.1 Localization Preview

**[Download 5.7.1 for Windows x64 (ZIP, 20.1 MiB)](https://github.com/aymmmmmm/OctoCN/releases/download/v5.7.1/OctoCN-5.7.1-x64.zip)** · [ZIP checksum](https://github.com/aymmmmmm/OctoCN/releases/download/v5.7.1/OctoCN-5.7.1-x64.zip.sha256) · [Release notes](https://github.com/aymmmmmm/OctoCN/releases/tag/v5.7.1)

ZIP SHA-256　`d253446d4f106e7c99759b3390411c246312978154ec3fcab3b49228559da11a`

For OctoWoW Forever 1.60.1.70938 prod20. Version 5.7.1 checks whether the original files are readable separately from whether the indexes have room for new entries. When space is tight, core translations and installed artwork take priority. After an official update, recovery checks the current build before moving any files.

**Install or upgrade**　Keep your original installer and restore backups. Close the game and official launcher, extract the ZIP and run `OctoCN-5.7.1-x64.exe`. Look for “5.7.1 汉化预览版” in the window title.

- For a first install, select your client folder under **汉化管理** (Localization) and click **安装中文** (Install Chinese).
- Upgrading from 5.7.0, including Preview 3, requires no uninstall. Select each existing client folder under **汉化管理**, click **检查文件** (Check files), then follow the prompt to upgrade or update the localization. Replacing the EXE alone leaves installed resources unchanged.

> **If installation fails**, select **操作详情 → 导出诊断** (Operation details → Export diagnostics) before switching clients or closing the window. A message such as `data.091 10/16` means the index references 10 of 16 segment headers. The file may still be present. Some read-only checks can continue, but writing still requires `16/16`. Keep the volumes, indexes and cache intact.

Offline checks passed. Live testing on Windows is pending. This build includes the 58 quest text revisions and Chinese titles for 154 NPCs from [Preview 2](https://github.com/aymmmmmm/OctoCN/releases/tag/v5.7.0-preview.2).

[Illustrated guide in Chinese](docs/玩家图文指南.md) · [Offline guide](docs/guide/OctoCN-玩家图文指南.html) · [Report an issue](https://github.com/aymmmmmm/OctoCN/issues/new)

[Original 5.7.0 EXE](https://github.com/aymmmmmm/OctoCN/raw/3a35f58bb99e8d8b4e4f560df7388c03e43d6b22/releases/5.7.0/OctoCN-5.7.0-Unified-Experimental-x64.exe) · [Original checksum](https://github.com/aymmmmmm/OctoCN/blob/3a35f58bb99e8d8b4e4f560df7388c03e43d6b22/releases/5.7.0/SHA256.txt) · [Original test report in Chinese](docs/5.7.0.md)

![Offline preview of the desktop sign-in page with fictional accounts](docs/5.7.0/login.png)

## Install, update or restore

The desktop app uses Chinese labels. Match the labels below to the controls on screen.

| Situation | What to do |
|---|---|
| First installation | Let the official update finish. Close the game and launcher. Select the local folder containing both `Data` and `_forever_`. The full path must be at most 112 characters. Open **汉化管理** (Localization) and click **安装中文** (Install Chinese). |
| Already using 5.6.6 or 5.6.7 with both language branches | Try launching with the 5.7.1 app. To update the desktop shortcut, close the game and launcher, then upgrade under **汉化管理**. |
| The game updated or Chinese text looks wrong | Click **检查文件** (Check files) and follow the repair or update prompt. Keep your restore backups. |
| Return to English | Close the game and launcher, select the same client folder, and click **还原英文** (Restore English) under **汉化管理**. |

OctoCN keeps existing Chinese fonts by default. It can use matching Chinese maps and loading screens from a local Battle.net installation. A first-time installation can proceed with text alone. If an upgrade would lose installed artwork, OctoCN keeps the previous installation. Restore access to the artwork source or explicitly disable the option before applying the change.

![Offline preview of the localization settings](docs/5.7.0/localization.png)

## Sign-in and accounts

- Choose **手动登录** (Manual sign-in) to play without adding an account or calibrating the form. The desktop app also supports account groups, search, pinning and drag-to-reorder.
- **在本机加密保存密码** saves a password locally in encrypted form for the current Windows user and client folder. With saving off, a newly entered password lasts for this session only. Versions 5.6.6, 5.6.7, 5.7.0 and 5.7.1 share the same account records. Changes to those records affect all of these versions.
- **Preview only** — Enable **双击快捷登录** in Settings for each client folder, then double-click an account row. A normal launch never submits a login. Handle age notices and verification prompts yourself.
- With one game instance in the selected folder and a password available, the app attempts one submission only if it can identify the account field, protected password field and sign-in button on the foreground login page. It stops if another account is present or the target changes. Custom-drawn forms may require assisted or manual sign-in.
- To use assisted entry, calibrate each field first. Confirm the account field with **F8** and the password field with **F9**, then submit manually. Calibration records positions and cannot detect which field has focus. **Check that the cursor is in the password field before pressing F9.** If in doubt, cancel and type manually.

## Check the active language

**启动无限** (Launch Forever) uses the 5.6.7 launch flow. With both language branches installed and the expected official components available, OctoCN requests a launch and tries to restore Simplified Chinese text while keeping your voice settings. If prompted, use the official launcher. If the result is unclear, check whether the game is already running before trying again.

**设置 → 启动诊断** (Settings → Launch diagnostics) shows the configuration readback. After entering the game with a character, run `/run print(GetLocale())` in chat. Exit completely and repeat from the same launch entry. Both runs should return `zhCN`.

## Reporting a problem

Include your game build, OctoCN version, steps to reproduce and the actual result. For missing or incorrect translations, include the quest or NPC name, the exact text and where it appeared. Redact account details in screenshots. Keep passwords, sign-in records, private settings and full diagnostic logs out of public reports.

## Development and compatibility

This repository maintains a single 5.7.1 source tree. Preserve compatibility with existing installation records, language resources and local account formats. The [build guide](docs/build.md), [integration checklist](docs/integration.md) and [changelog](CHANGELOG.md) are in Chinese.

| Location | Responsibility |
|---|---|
| [Core](src/Core/) | CASC, native assets, data tables and integrity checks |
| [Installer](src/Installer/) | Installation, updates, restoration, migration and interruption recovery |
| [Localization](src/Localization/) | Language branches, scripts, fonts, translations and tooltips |
| [Launcher](src/Launcher/) | Official launch flow, settings readback and shortcuts |
| [Accounts](src/Accounts/) | Client profiles, sign-in records and input target checks |
| [UI](src/UI/) | Windows, pages, interactions and background tasks |
| [assets](assets/) · [data](data/) | Embedded artwork, resource indexes and input checksums |
| [tools](tools/) · [tests](tests/) | Build tools, offline tests and compatibility fixtures |

Run this check from the repository root to verify the 66 production inputs against the original 5.7.0 manifest and the preview changes. It works without a game client.

```sh
python -B octocn.py check --baseline
```

The full Windows offline suite runs with `python -B octocn.py verify`. It requires the private dictionaries, resource package and historical test data listed in the [build guide](docs/build.md). Keep those inputs, account data, test outputs and executable files out of source commits.
